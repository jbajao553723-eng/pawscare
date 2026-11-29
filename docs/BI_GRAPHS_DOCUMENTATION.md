# PawCare Business Intelligence & Role Dashboard Documentation

This document explains **why each of the six Business Intelligence (BI) graphs exists**, how each graph is calculated from SQL Server operational records, what threshold triggers leadership action, and how **Tenant B (Promotional Plan — PawCare Taguig)** role dashboards align strictly with each actor's permissions and subscription entitlements.

---

## 1. Tenant B Role Dashboard Alignment (Promotional Plan)

Tenant B (`PawCareTaguig` / `tenant-b`) runs on the **Promotional (`PROMO`)** subscription, which enables:
- **Enabled:** Client Profiles, Appointments, Inquiries, Complaints & Feedback, Reminders & Follow-ups, Promotional Offers, Consultations & Treatment, Medical Records, Client Satisfaction, Business Intelligence Reports, and Full Cloud Backup.
- **Not Included on Promotional Plan:** Inventory, Multi-Branching, and Incremental Sync (reserved for Full Clinic).

Every Tenant B actor dashboard shows only widgets, metrics, and navigation actions permitted by both **Role Access Control** and **Subscription Entitlement**:

| Actor (Tenant B Account) | Dashboard Focus | Key Widgets & Metrics | Role & Plan Boundaries Enforced |
|---|---|---|---|
| **Receptionist** (`receptionistb` — Sam Reyes) | Front desk & client outreach | Visits today, Open inquiries, Reminders due, Deliverable offers; Today's schedule, Assigned follow-ups due, Needs attention queue, **Promotional outreach queue** (remaining eligible consented reach + pending approval/revisions), Recent activity | No BI reports, no promotion approval controls, no clinical charts, no inventory |
| **Manager** (`managerb` — Jamie Tan) | Operations, retention & promotional oversight | Registered clients (with opted-in count), Upcoming visits, Client satisfaction, Open escalations; 2 live decision charts (**Client visit recency** & **Campaign conversion pulse**); Today's schedule, **Experience themes needing attention**, Manager priority queue, **Read-only Promotional intelligence brief** linked to 6-graph BI | Read-only oversight of promotions via BI; cannot create/approve campaigns; no inventory, audit, or clinical records |
| **Veterinarian** (`veterinarianb` — Dr. Noah Lim) | Clinical workbench | Assigned today, Open consultations, Visits needing notes, **Patients in directory**; Assigned patient visits, Consultations in progress, Clinical follow-up plans, **Recent medical records & care plans** | **No inventory buttons, cards, or stock alerts** on Tenant B (since Inventory is not in the Promotional plan); no promotions, reminders, or BI reports |
| **Admin/Owner** (`adminb` — Morgan Yu) | Branch governance, campaign approvals & data protection | Staff accounts, Promotions to review (with marketing consent pool %), Cloud backup status, Recent audit events; Branch staff coverage, **Governance & campaign approvals** (with consent compliance + link to 6-graph BI), **Plan-aware System & data protection** (Promotional plan + SMTP + Branch satisfaction + Full Cloud Backup), Recent branch audit trail | Does not show Incremental Sync outbox queues on Promotional plan; full governance access to staff, approvals, BI, audit logs, and cloud backup |

---

## 2. Six Promotional BI Graphs (Tenant B & Full Clinic Plans)

Access: **Manager** and **Admin/Owner** only (`RoleAccessPolicy.CanViewBusinessIntelligence`).  
Every graph is rendered in `MainWindow.BusinessIntelligence.cs`, calculated live in `BusinessIntelligenceService.cs`, and exported with its rationale, owner, formula, action trigger, finding, and data source in `MainWindow.Reporting.cs` (CSV and Print).

| # | Graph Title | Chart Type | Decision Owner | Core Decision Purpose (Why It Exists) | Formula & SQL Source | Action Trigger |
|---|---|---|---|---|---|---|
| **1** | **Campaign reach and claims** | Proportional Stacked Horizontal Bar | Manager & Admin/Owner | Measures **funnel scale and leakage** per campaign. Bar lengths are scaled proportionally to total reach so leadership cannot confuse high message volume with real clinic redemptions. | `Unclaimed = Reach - Claims`; `Verified = Claims` (`Promotions.Reach`, `Promotions.Claims`, `Promotions.Status`) | Act when a delivered campaign has **> 90% unclaimed reach** (conversion < 10%) or high reach with zero claims. |
| **2** | **Campaign approval pipeline** | Semantic Column Chart | Admin/Owner | Enforces **pre-launch governance and compliance**. Exposes approval bottlenecks (`Needs review`) and revision loops (`Rejected`) before seasonal clinic campaign windows expire. | Count of promotions grouped by `Promotions.Approval` (`Draft`, `Needs review`, `Approved`, `Rejected`) | Act when any campaign waits **> 24 hours** in `Needs review` or when `Rejected` drafts remain unrevised. |
| **3** | **Audience segment performance** | Proportional Stacked Horizontal Bar | Manager & Admin/Owner | Validates **targeting precision** across consented pet-owner cohorts (`Senior pets`, `New puppy leads`, `Dental care`, `Inactive clients`, `All consented`) to prevent over-messaging and opt-in fatigue. | Per `Promotions.Audience`: `Unclaimed = Sum(Reach) - Sum(Claims)`, `Verified = Sum(Claims)`, `Conversion = Sum(Claims)/Sum(Reach) × 100` | Act when a segment converts **< 10%** after reaching >= 25 clients or trails the leading segment by > 5 percentage points. |
| **4** | **Campaign channel effectiveness** | Benchmark Horizontal Bar | Manager & Admin/Owner | Measures **delivery channel ROI** across `SMS + Email`, `Email`, and `SMS` using verified clinic claims rather than staff assumptions. Color-coded against the 10% target. | `Channel Claim Rate = (Sum(Claims) / Sum(Reach)) × 100` grouped by `Promotions.Channel` | Act when any active delivery channel falls **below the 10% conversion benchmark**. |
| **5** | **Client experience by category** | Benchmark Horizontal Bar (Risk-First) | Manager & Admin/Owner | Acts as a **retention & churn guardrail**. Promotional discounts cannot sustain clinic growth if operational friction (such as Billing or Wait time) drives clients away. Sorted lowest-first to surface risk immediately. | `Experience Score = (Avg(Feedback.Rating) / 5.0) × 100` grouped by `Feedback.Category` (with open escalation counts) | Act immediately whenever any service theme drops **below 80% (4.0/5.0 average)** or carries open escalations. |
| **6** | **Campaign conversion** | Benchmark Horizontal Bar | Manager & Admin/Owner | Ranks **offer efficiency independent of audience size**, complementing Graph 1's raw volume view so high-converting targeted offers are identified, benchmarked, and replicated. | `Offer Conversion = (Claims / Reach) × 100` for campaigns where `Reach > 0` (`Promotions.Reach`, `Promotions.Claims`, `Promotions.OfferValue`) | Act when an active or completed offer scores **below the 10% conversion benchmark**. |

### Why Graphs 1 and 6 Are Both Necessary (Not Redundant)
- **Graph 1 (`Campaign reach and claims`)** answers a **volume & leakage** question: *"How many total clients did we reach, and how big is the unclaimed gap?"* A large campaign with 184 reached and 27 claims drives far more absolute clinic visits than a tiny 10-client test.
- **Graph 6 (`Campaign conversion`)** answers an **efficiency & repeatability** question: *"Percentage-wise, which offer mechanic converted best per client reached?"* A smaller campaign (e.g., 76 reached, 12 claims = 15.8%) can outperform a larger campaign in conversion efficiency and should be scaled next.

---

## 3. Six Operational BI Graphs (Main Transaction Plan — Tenant A)

When a tenant does not subscribe to the Promotions module, the BI suite automatically switches to six operational decision graphs with the same governance structure:

| # | Graph Title | Chart Type | Decision Owner | Core Decision Purpose | Action Trigger |
|---|---|---|---|---|---|
| **1** | **Appointment demand trend** | Line Chart with Y-Axis & Peak Marker | Manager & Admin/Owner | Forecasts weekly scheduled clinic load over a 9-week window to align staffing before peak weeks cause wait-time complaints. | Upcoming week exceeds average weekly load by >= 25%. |
| **2** | **Appointment pipeline** | Semantic Column Chart | Manager | Exposes confirmation bottlenecks (`Pending`, `Scheduled`) and cancellation drop-off. | Completion rate < 75% or `Pending`/`Cancelled` > 20%. |
| **3** | **Service demand portfolio** | Horizontal Bar | Manager & Admin/Owner | Identifies top clinical services driving visit volume for room, schedule, and supply allocation. | Top two services exceed 60% of total volume or preventive care trails targets. |
| **4** | **Inquiry backlog by category** | Proportional Stacked Horizontal Bar | Manager | Surfaces unresolved inquiry debt across client topics so leads and post-visit questions are not dropped. | Any category has > 3 open inquiries or total open inquiries > 10. |
| **5** | **Inquiry channel effectiveness** | Benchmark Horizontal Bar | Manager | Measures inquiry resolution rate across intake channels (`Phone`, `Website`, `Messenger`, `Walk-in`). | Any active channel drops below 80% resolution rate. |
| **6** | **Client experience by category** | Benchmark Horizontal Bar (Risk-First) | Manager & Admin/Owner | Highlights lowest-rated service themes and open complaints to protect client retention. | Any service category falls below 80% (4.0/5.0 average). |

---

## 4. Auditability & Reporting Evidence

Every graph's documentation is embedded directly into the software rather than kept only in external slides:
1. **In-App BI Dashboard (`MainWindow.BusinessIntelligence.cs`):** Each card displays its graph index (`GRAPH 1 OF 6`), `Decision Owner` badge, `Business Question`, sample size (`n=...`), SQL entity `Source`, live `Finding`, `Recommended action`, **`Why this graph matters`**, **`Action trigger`**, and **`Formula`**.
2. **CSV & Printable Reports (`MainWindow.Reporting.cs`):** Exporting CSV or printing the BI report writes every graph's `Business question`, `Decision rationale`, `Decision owner`, `Action trigger`, `Formula`, `Finding`, `Recommended action`, `Source`, and underlying data points.
