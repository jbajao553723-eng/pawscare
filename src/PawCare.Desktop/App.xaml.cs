using System.Collections.Concurrent;
using System.Windows;
using Microsoft.Data.SqlClient;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;
using PawCare.Desktop.Views;

namespace PawCare.Desktop;

public partial class App : Application
{
    public static IReadOnlyList<ServerProfile> Servers { get; } = PawCare.Desktop.Services.DatabasePaths.ConfiguredServers();
    public static ServerProfile SelectedServer { get; private set; } = Servers[0];
    public static DatabasePaths DatabasePaths { get; private set; } = PathsFor(SelectedServer);
    public static MasterDatabase MasterDatabase { get; private set; } = new(DatabasePaths);
    public static TenantRecord? ActiveTenant { get; private set; }
    public static ClinicDataStore DataStore { get; private set; } = null!;
    public static CloudSyncService SyncService { get; private set; } = null!;

    private static readonly ConcurrentDictionary<string, (DatabasePaths Paths, MasterDatabase Master)> ServerCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object ServerLock = new();
    private static int _warmUpStarted;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (!e.Args.Contains("--initialize-database", StringComparer.OrdinalIgnoreCase))
        {
            _ = Task.Run(WarmUpDefaultServer);
            new LoginWindow().Show();
            return;
        }
        try
        {
            InitializeSelectedServer();
            Shutdown(0);
        }
        catch (Exception exception) when (exception is SqlException or UnauthorizedAccessException or InvalidOperationException)
        {
            MessageBox.Show(
                $"PawCare could not initialize SQL Server at {DatabasePaths.ServerName}.\n\n{exception.Message}\n\nRun scripts\\configure-sqlserver.ps1, then try again.",
                "Database connection failed",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static DatabasePaths PathsFor(ServerProfile server) =>
        new(serverName: server.Instance, databasePrefix: server.DatabasePrefix,
            mirrorDirectory: server.MirrorDirectory, tenantId: server.TenantId);

    public static MasterDatabase OpenMaster(ServerProfile server)
    {
        var key = $"{server.Instance}|{server.DatabasePrefix}";
        if (ServerCache.TryGetValue(key, out var cached))
            return cached.Master;
        var paths = PathsFor(server);
        var master = new MasterDatabase(paths);
        master.Initialize();
        ServerCache[key] = (paths, master);
        return master;
    }

    public static void WarmUpDefaultServer()
    {
        if (Interlocked.Exchange(ref _warmUpStarted, 1) != 0) return;
        try
        {
            SelectServer(Servers[0]);
            _ = new LoginRouteDirectory(PathsFor(Servers[0])).Resolve("__warmup__");
        }
        catch
        {
            Interlocked.Exchange(ref _warmUpStarted, 0);
        }
    }

    public static UserSession? AuthenticateRouted(string username, string password)
    {
        var directoryPaths = PathsFor(Servers[0]);
        var directory = new LoginRouteDirectory(directoryPaths);
        var route = directory.Resolve(username);
        if (route is not null)
        {
            var server = Servers.SingleOrDefault(x =>
                string.Equals(x.Instance, route.ServerName, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("This account points to a server that is not configured on this PawCare installation.");
            SelectServer(server);
            var session = MasterDatabase.Authenticate(username, password);
            if (session is null) return null;
            if (session.Role != UserRole.SuperAdmin &&
                !string.Equals(session.TenantId, route.TenantId, StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("The account tenant does not match its central login route.");
            return session;
        }

        // Self-healing fallback: if a staff or admin account was created in PawCareMaster
        // before its MasterCRMJ LoginRoutes entry existed, authenticate against configured
        // servers and automatically register its central route so future logins route directly.
        foreach (var server in Servers)
        {
            SelectServer(server);
            var session = MasterDatabase.Authenticate(username, password);
            if (session is null) continue;
            if (session.Role != UserRole.SuperAdmin && !string.IsNullOrWhiteSpace(session.TenantId))
            {
                var tenant = MasterDatabase.GetTenant(session.TenantId);
                directory.UpsertUserRoute(tenant, username, isActive: true);
            }
            return session;
        }

        return null;
    }

    public static void SelectServer(ServerProfile server)
    {
        lock (ServerLock)
        {
            var key = $"{server.Instance}|{server.DatabasePrefix}";
            if (!ServerCache.TryGetValue(key, out var entry))
            {
                var paths = PathsFor(server);
                var master = new MasterDatabase(paths);
                master.Initialize();
                entry = (paths, master);
                ServerCache[key] = entry;
            }
            if (ReferenceEquals(server, SelectedServer) && ReferenceEquals(MasterDatabase, entry.Master))
                return;
            DatabasePaths = entry.Paths;
            MasterDatabase = entry.Master;
            SelectedServer = server;
            ActiveTenant = null;
            DataStore = null!;
            SyncService = null!;
        }
    }

    private static void InitializeSelectedServer()
    {
        SelectServer(SelectedServer);
        foreach (var tenant in MasterDatabase.GetTenants())
            foreach (var branch in MasterDatabase.GetBranches(tenant.Id).Where(x => x.IsActive))
                new ClinicDataStore(branch.DatabasePath, tenant.Id, paths: DatabasePaths, branchId: branch.Id).Load();
    }

    public static UserSession ActivateSession(UserSession session, BranchRecord? chosenBranch = null)
    {
        var tenant = string.IsNullOrWhiteSpace(session.TenantId)
            ? MasterDatabase.GetTenants().First()
            : MasterDatabase.GetTenant(session.TenantId);
        var branch = chosenBranch ?? MasterDatabase.GetBranches(tenant.Id).FirstOrDefault(x => x.IsActive)
            ?? throw new InvalidOperationException("This organization has no active branch.");
        if (branch.TenantId != tenant.Id || !branch.IsActive)
            throw new UnauthorizedAccessException("The selected branch is not active for this organization.");
        var resolved = string.IsNullOrWhiteSpace(session.TenantId)
            ? session with { TenantId = tenant.Id, TenantName = tenant.Name }
            : session;
        resolved = resolved with { BranchId = branch.Id, BranchName = branch.Name };
        ActiveTenant = tenant;
        DataStore = new ClinicDataStore(branch.DatabasePath, tenant.Id, resolved.UserId, resolved.Name, DatabasePaths, branch.Id);
        DataStore.Load();
        DataStore.SetActor(resolved);
        SyncService = new CloudSyncService(DatabasePaths, DataStore);
        return resolved;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { DataStore?.Save(); }
        catch (Exception exception) when (exception is DataConcurrencyException or UnauthorizedAccessException or InvalidOperationException or SqlException) { }
        base.OnExit(e);
    }
}
