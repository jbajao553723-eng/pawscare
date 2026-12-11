using Microsoft.EntityFrameworkCore;
using PawCare.Infrastructure.Data;
using PawCare.Infrastructure.Services;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("MasterErp")
    ?? throw new InvalidOperationException("Connection string 'MasterErp' is missing.");

builder.Services.AddDbContext<MasterErpDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddDbContext<TenantErpDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("TenantErp")));
builder.Services.AddScoped<ITenantDatabaseResolver, TenantDatabaseResolver>();
builder.Services.AddScoped<ITenantDbContextFactory, TenantDbContextFactory>();
builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapControllers();

app.Run();
