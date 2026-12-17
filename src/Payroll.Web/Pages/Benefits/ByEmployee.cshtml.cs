using Microsoft.AspNetCore.Mvc;
using Payroll.Web.Api;
using Payroll.Web.Security;

namespace Payroll.Web.Pages.Benefits;

[CompanyRoles(CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver)]
public sealed class ByEmployeeModel(IBenefitsApi benefits, IPeopleApi people) : PayrollPageModel
{
    [BindProperty(SupportsGet = true)] public Guid? EmployeeId { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? EditAssociationId { get; set; }
    [BindProperty] public Guid? AssociationId { get; set; }

    [BindProperty]
    public EmployeeBenefitAssociationRequest AssociationInput { get; set; } =
        new(Guid.Empty, Guid.Empty, DateOnly.FromDateTime(DateTime.UtcNow), null);

    public PagedResult<EmployeeBenefitAssociationDto> Associations { get; private set; } = new([], 1, 25, 0);
    public IReadOnlyList<EmployeeDto> Employees { get; private set; } = [];
    public IReadOnlyList<BenefitItemDto> BenefitItems { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> EmployeeNames { get; private set; } = new Dictionary<Guid, string>();
    public bool CanManage => Me.IsInRole(RoleSets.PayrollOperations);

    public async Task OnGetAsync()
    {
        await LoadAsync();
        if (EditAssociationId is { } id)
        {
            var association = Associations.Items.FirstOrDefault(x => x.Id == id);
            if (association is not null)
            {
                AssociationId = association.Id;
                EmployeeId = association.EmployeeId;
                AssociationInput = new(
                    association.EmployeeId,
                    association.BenefitItemId,
                    association.EffectiveFrom,
                    association.EffectiveTo);
            }
        }
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        ModelState.Clear();
        if (TryValidateModel(AssociationInput, nameof(AssociationInput))
            && await TryAsync(async () =>
            {
                if (AssociationId is { } id)
                {
                    await benefits.UpdateEmployeeAssociationAsync(id, AssociationInput, Ct);
                }
                else
                {
                    await benefits.CreateEmployeeAssociationAsync(AssociationInput, Ct);
                }
            }))
        {
            Success = AssociationId is null ? "Employee benefit association created." : "Employee benefit association updated.";
            return RedirectToPage(new { employeeId = AssociationInput.EmployeeId });
        }

        EmployeeId = AssociationInput.EmployeeId;
        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostDeactivateAsync(Guid id, Guid employeeId)
    {
        await TryFlashAsync(() => benefits.DeleteEmployeeAssociationAsync(id, Ct), "Employee benefit association deactivated.");
        return RedirectToPage(new { employeeId });
    }

    private async Task LoadAsync()
    {
        Employees = await PagedLookup.AllAsync((p, s) => people.EmployeesAsync(
            new EmployeeFilter(null, null, null, EmploymentStatus.Active), p, s, Ct));
        var allBenefitItems = (await benefits.ItemsAsync(1, 200, Ct)).Items;
        var arlBenefitItemIds = allBenefitItems
            .Where(item => item.Code.StartsWith("ARL", StringComparison.OrdinalIgnoreCase))
            .Select(item => item.Id)
            .ToHashSet();
        BenefitItems = allBenefitItems
            .Where(item => !arlBenefitItemIds.Contains(item.Id))
            .ToArray();
        EmployeeNames = Employees.ToDictionary(e => e.Id, e => $"{e.EmployeeNumber} — {e.FullName}");
        if (EmployeeId is { } employeeId)
        {
            var associations = await benefits.EmployeeAssociationsAsync(employeeId, 1, 100, Ct);
            var visibleAssociations = associations.Items
                .Where(association => !arlBenefitItemIds.Contains(association.BenefitItemId))
                .ToArray();
            Associations = new(visibleAssociations, associations.Page, associations.PageSize, visibleAssociations.Length);
            AssociationInput = AssociationInput with { EmployeeId = employeeId };
        }
    }
}
