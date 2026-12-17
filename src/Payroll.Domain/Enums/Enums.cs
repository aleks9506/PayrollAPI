namespace Payroll.Domain.Enums;

public enum CompanyRole
{
    Administrator,
    HumanResources,
    Payroll,
    Approver,
    Employee
}

public enum PayFrequency { Weekly, Biweekly, Monthly }

public enum PayType { Salaried, Hourly, Commission }

public enum EmploymentStatus { Active, Inactive, Terminated }

public enum WorkModality { OnSite, Hybrid, Telework, WorkFromHome }

public enum AllowanceType { Transportation, DigitalConnectivity }

public enum PayrollPeriodStatus { Open, Cancelled }

public enum PayrollRunStatus
{
    Draft,
    Calculated,
    Submitted,
    Approved,
    Rejected,
    Closed,
    Cancelled
}

public enum PayrollItemCategory { Earning, Deduction, EmployerContribution, StatutoryBenefit }

public enum CalculationMethod
{
    /// <summary>Base salary adjusted by a configured pay-frequency factor.</summary>
    BaseSalary,
    /// <summary>Amount supplied through payroll adjustments.</summary>
    FixedAmount,
    /// <summary>Configured, effective-dated percentage of gross earnings.</summary>
    RulePercentage,
    /// <summary>Statutory deduction produced by the company's country calculator; the item Code must equal the calculator's deduction code.</summary>
    CountryStatutory
}

public enum PayerType { Employee, Employer, Both }

public enum VacationTransactionType { Accrual, Use, Adjustment }

public enum ApprovalDecision { Approved, Rejected }
