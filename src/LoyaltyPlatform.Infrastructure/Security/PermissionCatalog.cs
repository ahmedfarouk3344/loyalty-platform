namespace LoyaltyPlatform.Infrastructure.Security;

/// <summary>
/// The fixed permission set. Codes are "&lt;module&gt;.&lt;action&gt;" and are embedded in the access token, so
/// authorization never needs a database round trip.
/// </summary>
public static class PermissionCatalog
{
    public const string BusinessRead = "business.read";
    public const string BusinessWrite = "business.write";
    public const string BranchesRead = "branches.read";
    public const string BranchesWrite = "branches.write";
    public const string EmployeesRead = "employees.read";
    public const string EmployeesWrite = "employees.write";
    public const string CustomersRead = "customers.read";
    public const string CustomersWrite = "customers.write";
    public const string ProgramsRead = "programs.read";
    public const string ProgramsWrite = "programs.write";
    public const string RewardsRead = "rewards.read";
    public const string RewardsWrite = "rewards.write";
    public const string ScannerScan = "scanner.scan";
    public const string ScannerRedeem = "scanner.redeem";
    public const string LedgerRead = "ledger.read";
    public const string LedgerReverse = "ledger.reverse";
    public const string WalletManage = "wallet.manage";
    public const string AnalyticsRead = "analytics.read";

    public static readonly IReadOnlyList<(string Code, string Module, string Description)> All = new[]
    {
        (BusinessRead, "business", "View business profile and settings"),
        (BusinessWrite, "business", "Edit business profile and settings"),
        (BranchesRead, "branches", "View branches"),
        (BranchesWrite, "branches", "Create and edit branches"),
        (EmployeesRead, "employees", "View employees"),
        (EmployeesWrite, "employees", "Invite and edit employees"),
        (CustomersRead, "customers", "View customers"),
        (CustomersWrite, "customers", "Create and edit customers"),
        (ProgramsRead, "programs", "View loyalty programs"),
        (ProgramsWrite, "programs", "Create and edit loyalty programs"),
        (RewardsRead, "rewards", "View rewards"),
        (RewardsWrite, "rewards", "Create and edit rewards"),
        (ScannerScan, "scanner", "Scan a card and add stamps or points"),
        (ScannerRedeem, "scanner", "Redeem a reward"),
        (LedgerRead, "ledger", "View the loyalty ledger"),
        (LedgerReverse, "ledger", "Reverse a loyalty transaction"),
        (WalletManage, "wallet", "Manage wallet issuer settings"),
        (AnalyticsRead, "analytics", "View analytics")
    };

    public static readonly string[] OwnerPermissions = All.Select(p => p.Code).ToArray();

    public static readonly string[] ManagerPermissions = new[]
    {
        BusinessRead, BranchesRead, BranchesWrite, EmployeesRead, CustomersRead, CustomersWrite,
        ProgramsRead, ProgramsWrite, RewardsRead, RewardsWrite, ScannerScan, ScannerRedeem,
        LedgerRead, LedgerReverse, AnalyticsRead
    };

    public static readonly string[] StaffPermissions = new[]
    {
        BusinessRead, BranchesRead, CustomersRead, CustomersWrite, ProgramsRead, RewardsRead,
        ScannerScan, ScannerRedeem, LedgerRead
    };

    public const string OwnerRole = "Owner";
    public const string ManagerRole = "Manager";
    public const string StaffRole = "Staff";
}
