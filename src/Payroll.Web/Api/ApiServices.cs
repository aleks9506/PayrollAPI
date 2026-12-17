using System.Net.Http.Json;
using Payroll.Web.Security;

namespace Payroll.Web.Api;

public sealed record LoginRequest(string Email, string Password);

/// <summary>Pages through every page of a list endpoint. Intended for dropdown lookups and small reference sets only.</summary>
public static class PagedLookup
{
    public static async Task<IReadOnlyList<T>> AllAsync<T>(Func<int, int, Task<PagedResult<T>>> fetch)
    {
        var all = new List<T>();
        for (var page = 1; ; page++)
        {
            var result = await fetch(page, 200);
            all.AddRange(result.Items);
            if (all.Count >= result.TotalCount || result.Items.Count == 0)
            {
                return all;
            }
        }
    }
}

public interface IAuthApi
{
    Task<TokenResponse> LoginAsync(LoginRequest request, CancellationToken ct);
    Task<CurrentUserDto> MeAsync(CancellationToken ct);
    Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct);
    Task LogoutAsync(string refreshToken, CancellationToken ct);
}

public sealed class AuthApi(PayrollApiClient api, IHttpClientFactory factory) : IAuthApi
{
    public async Task<TokenResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        // Anonymous endpoint: use the client without the auth handler and without any session.
        var client = factory.CreateClient(PayrollApiClient.AnonymousClientName);
        using var response = await client.PostAsJsonAsync(PayrollApiClient.BasePath + "auth/login", request, PayrollApiClient.JsonOptions, ct);
        return await ReadAsync<TokenResponse>(response, ct);
    }

    public Task<CurrentUserDto> MeAsync(CancellationToken ct) => api.GetAsync<CurrentUserDto>(PayrollApiClient.Url("auth/me"), ct);

    public Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct) =>
        api.PostAsync(PayrollApiClient.Url("auth/change-password"), request, ct);

    public Task LogoutAsync(string refreshToken, CancellationToken ct) =>
        api.PostAsync(PayrollApiClient.Url("auth/logout"), new { refreshToken }, ct);

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            string title = response.ReasonPhrase ?? "Request failed";
            string? detail = null;
            try
            {
                var problem = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(PayrollApiClient.JsonOptions, ct);
                if (problem.TryGetProperty("detail", out var d) && d.ValueKind == System.Text.Json.JsonValueKind.String) detail = d.GetString();
                if (problem.TryGetProperty("title", out var t) && t.ValueKind == System.Text.Json.JsonValueKind.String) title = t.GetString() ?? title;
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or NotSupportedException)
            {
                // Non-JSON error body.
            }

            throw new ApiException((int)response.StatusCode, title, detail, null);
        }

        return (await response.Content.ReadFromJsonAsync<T>(PayrollApiClient.JsonOptions, ct))!;
    }
}

public interface ICompanyApi
{
    Task<PagedResult<CompanyDto>> ListAsync(int page, int pageSize, CancellationToken ct);
    Task<CompanyDto> GetAsync(Guid id, CancellationToken ct);
    Task<CompanyDto> CreateAsync(CompanyRequest request, CancellationToken ct);
    Task<CompanyDto> UpdateAsync(Guid id, CompanyRequest request, CancellationToken ct);
    Task DeactivateAsync(Guid id, CancellationToken ct);
    Task<PagedResult<MembershipDto>> MembershipsAsync(Guid id, int page, int pageSize, CancellationToken ct);
    Task<MembershipDto> AddMembershipAsync(Guid id, AddMembershipRequest request, CancellationToken ct);
    Task<MembershipDto> UpdateMembershipAsync(Guid id, Guid userId, UpdateMembershipRequest request, CancellationToken ct);
    Task<TemporaryPasswordDto> ResetTemporaryPasswordAsync(Guid id, Guid userId, CancellationToken ct);
    Task RemoveMembershipAsync(Guid id, Guid userId, CancellationToken ct);
}

public sealed class CompanyApi(PayrollApiClient api) : ICompanyApi
{
    public Task<PagedResult<CompanyDto>> ListAsync(int page, int pageSize, CancellationToken ct) =>
        api.GetAsync<PagedResult<CompanyDto>>(PayrollApiClient.Url("companies", ("page", page), ("pageSize", pageSize)), ct);

    public Task<CompanyDto> GetAsync(Guid id, CancellationToken ct) => api.GetAsync<CompanyDto>(PayrollApiClient.Url($"companies/{id}"), ct);
    public Task<CompanyDto> CreateAsync(CompanyRequest request, CancellationToken ct) => api.PostAsync<CompanyDto>(PayrollApiClient.Url("companies"), request, ct);
    public Task<CompanyDto> UpdateAsync(Guid id, CompanyRequest request, CancellationToken ct) => api.PutAsync<CompanyDto>(PayrollApiClient.Url($"companies/{id}"), request, ct);
    public Task DeactivateAsync(Guid id, CancellationToken ct) => api.DeleteAsync(PayrollApiClient.Url($"companies/{id}"), ct);

    public Task<PagedResult<MembershipDto>> MembershipsAsync(Guid id, int page, int pageSize, CancellationToken ct) =>
        api.GetAsync<PagedResult<MembershipDto>>(PayrollApiClient.Url($"companies/{id}/memberships", ("page", page), ("pageSize", pageSize)), ct);

    public Task<MembershipDto> AddMembershipAsync(Guid id, AddMembershipRequest request, CancellationToken ct) =>
        api.PostAsync<MembershipDto>(PayrollApiClient.Url($"companies/{id}/memberships"), request, ct);

    public Task<MembershipDto> UpdateMembershipAsync(Guid id, Guid userId, UpdateMembershipRequest request, CancellationToken ct) =>
        api.PutAsync<MembershipDto>(PayrollApiClient.Url($"companies/{id}/memberships/{userId}"), request, ct);

    public Task<TemporaryPasswordDto> ResetTemporaryPasswordAsync(Guid id, Guid userId, CancellationToken ct) =>
        api.PostAsync<TemporaryPasswordDto>(PayrollApiClient.Url($"companies/{id}/memberships/{userId}/temporary-password"), null, ct);

    public Task RemoveMembershipAsync(Guid id, Guid userId, CancellationToken ct) =>
        api.DeleteAsync(PayrollApiClient.Url($"companies/{id}/memberships/{userId}"), ct);
}

/// <summary>Company-scoped calls: the selected company comes from the server-side session, never from the browser.</summary>
public interface IPeopleApi
{
    Task<PagedResult<EmployeeDto>> EmployeesAsync(EmployeeFilter filter, int page, int pageSize, CancellationToken ct);
    Task<EmployeeDto> EmployeeAsync(Guid id, CancellationToken ct);
    Task<EmployeeDto> CreateEmployeeAsync(EmployeeRequest request, CancellationToken ct);
    Task<EmployeeDto> UpdateEmployeeAsync(Guid id, EmployeeRequest request, CancellationToken ct);
    Task DeactivateEmployeeAsync(Guid id, CancellationToken ct);
    Task<EmployeePayScheduleDto?> CurrentPayScheduleAsync(Guid id, CancellationToken ct);
    Task<EmployeePayScheduleDto> AssignPayScheduleAsync(Guid id, AssignPayScheduleRequest request, CancellationToken ct);

    Task<PagedResult<TeamDto>> TeamsAsync(int page, int pageSize, CancellationToken ct);
    Task<TeamDto> TeamAsync(Guid id, CancellationToken ct);
    Task<TeamDto> CreateTeamAsync(TeamRequest request, CancellationToken ct);
    Task<TeamDto> UpdateTeamAsync(Guid id, TeamRequest request, CancellationToken ct);
    Task DeleteTeamAsync(Guid id, CancellationToken ct);

    Task<PagedResult<RepresentativeDto>> RepresentativesAsync(int page, int pageSize, CancellationToken ct);
    Task<RepresentativeDto> RepresentativeAsync(Guid id, CancellationToken ct);
    Task<RepresentativeDto> CreateRepresentativeAsync(RepresentativeRequest request, CancellationToken ct);
    Task<RepresentativeDto> UpdateRepresentativeAsync(Guid id, RepresentativeRequest request, CancellationToken ct);
    Task DeleteRepresentativeAsync(Guid id, CancellationToken ct);

    Task<PagedResult<DepartmentDto>> DepartmentsAsync(int page, int pageSize, CancellationToken ct);
    Task<DepartmentDto> DepartmentAsync(Guid id, CancellationToken ct);
    Task<DepartmentDto> CreateDepartmentAsync(DepartmentRequest request, CancellationToken ct);
    Task<DepartmentDto> UpdateDepartmentAsync(Guid id, DepartmentRequest request, CancellationToken ct);
    Task ActivateDepartmentAsync(Guid id, CancellationToken ct);
    Task DeleteDepartmentAsync(Guid id, CancellationToken ct);
}

public sealed class PeopleApi(PayrollApiClient api, IUserContext me) : IPeopleApi
{
    private string Base => $"companies/{me.RequireCompanyId()}";

    public Task<PagedResult<EmployeeDto>> EmployeesAsync(EmployeeFilter f, int page, int pageSize, CancellationToken ct) =>
        api.GetAsync<PagedResult<EmployeeDto>>(PayrollApiClient.Url($"{Base}/employees",
            ("search", f.Search), ("teamId", f.TeamId), ("representativeId", f.RepresentativeId), ("status", f.Status),
            ("page", page), ("pageSize", pageSize)), ct);

    public Task<EmployeeDto> EmployeeAsync(Guid id, CancellationToken ct) => api.GetAsync<EmployeeDto>(PayrollApiClient.Url($"{Base}/employees/{id}"), ct);
    public Task<EmployeeDto> CreateEmployeeAsync(EmployeeRequest r, CancellationToken ct) => api.PostAsync<EmployeeDto>(PayrollApiClient.Url($"{Base}/employees"), r, ct);
    public Task<EmployeeDto> UpdateEmployeeAsync(Guid id, EmployeeRequest r, CancellationToken ct) => api.PutAsync<EmployeeDto>(PayrollApiClient.Url($"{Base}/employees/{id}"), r, ct);
    public Task DeactivateEmployeeAsync(Guid id, CancellationToken ct) => api.DeleteAsync(PayrollApiClient.Url($"{Base}/employees/{id}"), ct);
    public Task<EmployeePayScheduleDto?> CurrentPayScheduleAsync(Guid id, CancellationToken ct) =>
        api.GetOptionalAsync<EmployeePayScheduleDto>(PayrollApiClient.Url($"{Base}/employees/{id}/pay-schedule"), ct);
    public Task<EmployeePayScheduleDto> AssignPayScheduleAsync(Guid id, AssignPayScheduleRequest r, CancellationToken ct) =>
        api.PutAsync<EmployeePayScheduleDto>(PayrollApiClient.Url($"{Base}/employees/{id}/pay-schedule"), r, ct);

    public Task<PagedResult<TeamDto>> TeamsAsync(int page, int pageSize, CancellationToken ct) =>
        api.GetAsync<PagedResult<TeamDto>>(PayrollApiClient.Url($"{Base}/teams", ("page", page), ("pageSize", pageSize)), ct);
    public Task<TeamDto> TeamAsync(Guid id, CancellationToken ct) => api.GetAsync<TeamDto>(PayrollApiClient.Url($"{Base}/teams/{id}"), ct);
    public Task<TeamDto> CreateTeamAsync(TeamRequest r, CancellationToken ct) => api.PostAsync<TeamDto>(PayrollApiClient.Url($"{Base}/teams"), r, ct);
    public Task<TeamDto> UpdateTeamAsync(Guid id, TeamRequest r, CancellationToken ct) => api.PutAsync<TeamDto>(PayrollApiClient.Url($"{Base}/teams/{id}"), r, ct);
    public Task DeleteTeamAsync(Guid id, CancellationToken ct) => api.DeleteAsync(PayrollApiClient.Url($"{Base}/teams/{id}"), ct);

    public Task<PagedResult<RepresentativeDto>> RepresentativesAsync(int page, int pageSize, CancellationToken ct) =>
        api.GetAsync<PagedResult<RepresentativeDto>>(PayrollApiClient.Url($"{Base}/representatives", ("page", page), ("pageSize", pageSize)), ct);
    public Task<RepresentativeDto> RepresentativeAsync(Guid id, CancellationToken ct) => api.GetAsync<RepresentativeDto>(PayrollApiClient.Url($"{Base}/representatives/{id}"), ct);
    public Task<RepresentativeDto> CreateRepresentativeAsync(RepresentativeRequest r, CancellationToken ct) => api.PostAsync<RepresentativeDto>(PayrollApiClient.Url($"{Base}/representatives"), r, ct);
    public Task<RepresentativeDto> UpdateRepresentativeAsync(Guid id, RepresentativeRequest r, CancellationToken ct) => api.PutAsync<RepresentativeDto>(PayrollApiClient.Url($"{Base}/representatives/{id}"), r, ct);
    public Task DeleteRepresentativeAsync(Guid id, CancellationToken ct) => api.DeleteAsync(PayrollApiClient.Url($"{Base}/representatives/{id}"), ct);

    public Task<PagedResult<DepartmentDto>> DepartmentsAsync(int page, int pageSize, CancellationToken ct) =>
        api.GetAsync<PagedResult<DepartmentDto>>(PayrollApiClient.Url($"{Base}/departments", ("page", page), ("pageSize", pageSize)), ct);
    public Task<DepartmentDto> DepartmentAsync(Guid id, CancellationToken ct) =>
        api.GetAsync<DepartmentDto>(PayrollApiClient.Url($"{Base}/departments/{id}"), ct);
    public Task<DepartmentDto> CreateDepartmentAsync(DepartmentRequest request, CancellationToken ct) =>
        api.PostAsync<DepartmentDto>(PayrollApiClient.Url($"{Base}/departments"), request, ct);
    public Task<DepartmentDto> UpdateDepartmentAsync(Guid id, DepartmentRequest request, CancellationToken ct) =>
        api.PutAsync<DepartmentDto>(PayrollApiClient.Url($"{Base}/departments/{id}"), request, ct);
    public Task ActivateDepartmentAsync(Guid id, CancellationToken ct) =>
        api.PostAsync(PayrollApiClient.Url($"{Base}/departments/{id}/activate"), null, ct);
    public Task DeleteDepartmentAsync(Guid id, CancellationToken ct) =>
        api.DeleteAsync(PayrollApiClient.Url($"{Base}/departments/{id}"), ct);
}

public interface IPayrollSetupApi
{
    Task<PagedResult<PayScheduleDto>> SchedulesAsync(int page, int pageSize, CancellationToken ct);
    Task<PayScheduleDto> ScheduleAsync(Guid id, CancellationToken ct);
    Task<PayScheduleDto> CreateScheduleAsync(PayScheduleRequest r, CancellationToken ct);
    Task<PayScheduleDto> UpdateScheduleAsync(Guid id, PayScheduleRequest r, CancellationToken ct);
    Task DeleteScheduleAsync(Guid id, CancellationToken ct);

    Task<PagedResult<PayrollPeriodDto>> PeriodsAsync(int page, int pageSize, CancellationToken ct);
    Task<PayrollPeriodDto> PeriodAsync(Guid id, CancellationToken ct);
    Task<PayrollPeriodDto> CreatePeriodAsync(PayrollPeriodRequest r, CancellationToken ct);
    Task<PayrollPeriodDto> UpdatePeriodAsync(Guid id, PayrollPeriodRequest r, CancellationToken ct);
    Task DeletePeriodAsync(Guid id, CancellationToken ct);

    Task<PagedResult<PayrollItemDefinitionDto>> ItemsAsync(int page, int pageSize, CancellationToken ct);
    Task<PayrollItemDefinitionDto> ItemAsync(Guid id, CancellationToken ct);
    Task<PayrollItemDefinitionDto> CreateItemAsync(PayrollItemDefinitionRequest r, CancellationToken ct);
    Task<PayrollItemDefinitionDto> UpdateItemAsync(Guid id, PayrollItemDefinitionRequest r, CancellationToken ct);
    Task DeleteItemAsync(Guid id, CancellationToken ct);

    Task<PagedResult<PayrollRuleDto>> RulesAsync(string? ruleType, int page, int pageSize, CancellationToken ct);
    Task<PayrollRuleDto> RuleAsync(Guid id, CancellationToken ct);
    Task<PayrollRuleDto> CreateRuleAsync(PayrollRuleRequest r, CancellationToken ct);
    Task<PayrollRuleDto> UpdateRuleAsync(Guid id, PayrollRuleRequest r, CancellationToken ct);
    Task<PayrollRuleDto> PublishRuleAsync(Guid id, CancellationToken ct);
    Task DeleteRuleAsync(Guid id, CancellationToken ct);

    Task<PagedResult<ExchangeRateDto>> RatesAsync(int page, int pageSize, CancellationToken ct);
    Task<ExchangeRateDto> RateAsync(Guid id, CancellationToken ct);
    Task<ExchangeRateDto> CreateRateAsync(ExchangeRateRequest r, CancellationToken ct);
    Task<ExchangeRateDto> UpdateRateAsync(Guid id, ExchangeRateRequest r, CancellationToken ct);
    Task DeleteRateAsync(Guid id, CancellationToken ct);

    Task<PagedResult<PayrollAdjustmentDto>> AdjustmentsAsync(Guid? periodId, int page, int pageSize, CancellationToken ct);
    Task<PayrollAdjustmentDto> AdjustmentAsync(Guid id, CancellationToken ct);
    Task<PayrollAdjustmentDto> CreateAdjustmentAsync(PayrollAdjustmentRequest r, CancellationToken ct);
    Task<PayrollAdjustmentDto> UpdateAdjustmentAsync(Guid id, PayrollAdjustmentRequest r, CancellationToken ct);
    Task DeleteAdjustmentAsync(Guid id, CancellationToken ct);

    Task<PayrollAdjustmentDto> CreateCommissionAsync(CommissionRequest r, CancellationToken ct);
    Task<PayrollAdjustmentDto> UpdateCommissionAsync(Guid id, CommissionRequest r, CancellationToken ct);
    Task<PayrollAdjustmentDto> CreateHolidayPremiumAsync(HolidayPremiumRequest r, CancellationToken ct);
    Task<IReadOnlyList<PublicHolidayDto>> HolidaysAsync(int year, int month, CancellationToken ct);
    Task<PublicHolidayDto> CreateHolidayAsync(PublicHolidayRequest r, CancellationToken ct);
    Task<IReadOnlyList<PublicHolidayDto>> DeleteHolidayAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<PublicHolidayDto>> SyncCalendarAsync(int year, int month, CancellationToken ct);

    Task<PagedResult<VacationEntitlementConfigurationDto>> VacationEntitlementConfigurationsAsync(int page, int pageSize, CancellationToken ct);
    Task<VacationEntitlementConfigurationDto> VacationEntitlementConfigurationAsync(Guid id, CancellationToken ct);
    Task<VacationEntitlementConfigurationDto> CreateVacationEntitlementConfigurationAsync(CreateVacationEntitlementConfigurationRequest r, CancellationToken ct);
    Task<VacationEntitlementConfigurationDto> UpdateVacationEntitlementConfigurationAsync(Guid id, UpdateVacationEntitlementConfigurationRequest r, CancellationToken ct);
    Task DeleteVacationEntitlementConfigurationAsync(Guid id, CancellationToken ct);
}

public interface IBenefitsApi
{
    Task<PagedResult<BenefitItemDto>> ItemsAsync(int page, int pageSize, CancellationToken ct);
    Task<BenefitItemDto> CreateItemAsync(BenefitItemRequest request, CancellationToken ct);
    Task<BenefitItemDto> UpdateItemAsync(Guid id, BenefitItemRequest request, CancellationToken ct);
    Task DeleteItemAsync(Guid id, CancellationToken ct);
    Task<BenefitItemDto> SetItemStatusAsync(Guid id, bool isActive, CancellationToken ct);
    Task<PagedResult<BenefitConfigurationDto>> ConfigurationsAsync(int page, int pageSize, CancellationToken ct);
    Task<BenefitConfigurationDto> CreateConfigurationAsync(BenefitConfigurationRequest request, CancellationToken ct);
    Task<BenefitConfigurationDto> UpdateConfigurationAsync(Guid id, BenefitConfigurationRequest request, CancellationToken ct);
    Task DeleteConfigurationAsync(Guid id, CancellationToken ct);
    Task<PagedResult<EmployeeBenefitAssociationDto>> EmployeeAssociationsAsync(Guid? employeeId, int page, int pageSize, CancellationToken ct);
    Task<EmployeeBenefitAssociationDto> CreateEmployeeAssociationAsync(EmployeeBenefitAssociationRequest request, CancellationToken ct);
    Task<EmployeeBenefitAssociationDto> UpdateEmployeeAssociationAsync(Guid id, EmployeeBenefitAssociationRequest request, CancellationToken ct);
    Task DeleteEmployeeAssociationAsync(Guid id, CancellationToken ct);
    Task<PagedResult<ArlRiskClassDto>> RiskClassesAsync(int page, int pageSize, CancellationToken ct);
    Task<ArlRiskClassDto> CreateRiskClassAsync(ArlRiskClassRequest request, CancellationToken ct);
    Task<PagedResult<EmployeeArlRiskClassDto>> EmployeeRiskClassesAsync(int page, int pageSize, CancellationToken ct);
    Task<EmployeeArlRiskClassDto> AssignEmployeeRiskClassAsync(EmployeeArlRiskClassRequest request, CancellationToken ct);
    Task DeleteEmployeeRiskClassAsync(Guid id, CancellationToken ct);
    Task<BenefitsInitializationDto> InitializeDefaultsAsync(CancellationToken ct);
    Task<PagedResult<AllowanceConfigurationDto>> AllowancesAsync(int page, int pageSize, CancellationToken ct);
    Task<AllowanceConfigurationDto> CreateAllowanceAsync(AllowanceConfigurationRequest request, CancellationToken ct);
    Task<AllowanceConfigurationDto> UpdateAllowanceAsync(Guid id, AllowanceConfigurationRequest request, CancellationToken ct);
    Task DeleteAllowanceAsync(Guid id, CancellationToken ct);
    Task<EmployeeAllowanceEligibilityDto> AllowanceEligibilityAsync(Guid employeeId, DateOnly? onDate, CancellationToken ct);
}

public sealed class BenefitsApi(PayrollApiClient api, IUserContext me) : IBenefitsApi
{
    private string Base => $"companies/{me.RequireCompanyId()}/benefits";
    public Task<PagedResult<BenefitItemDto>> ItemsAsync(int p, int s, CancellationToken ct) => api.GetAsync<PagedResult<BenefitItemDto>>(PayrollApiClient.Url($"{Base}/items", ("page", p), ("pageSize", s)), ct);
    public Task<BenefitItemDto> CreateItemAsync(BenefitItemRequest r, CancellationToken ct) => api.PostAsync<BenefitItemDto>(PayrollApiClient.Url($"{Base}/items"), r, ct);
    public Task<BenefitItemDto> UpdateItemAsync(Guid id, BenefitItemRequest r, CancellationToken ct) => api.PutAsync<BenefitItemDto>(PayrollApiClient.Url($"{Base}/items/{id}"), r, ct);
    public Task DeleteItemAsync(Guid id, CancellationToken ct) => api.DeleteAsync(PayrollApiClient.Url($"{Base}/items/{id}"), ct);
    public Task<BenefitItemDto> SetItemStatusAsync(Guid id, bool isActive, CancellationToken ct) => api.PostAsync<BenefitItemDto>(PayrollApiClient.Url($"{Base}/items/{id}/status"), new SetBenefitItemStatusRequest(isActive), ct);
    public Task<PagedResult<BenefitConfigurationDto>> ConfigurationsAsync(int p, int s, CancellationToken ct) => api.GetAsync<PagedResult<BenefitConfigurationDto>>(PayrollApiClient.Url($"{Base}/configurations", ("page", p), ("pageSize", s)), ct);
    public Task<BenefitConfigurationDto> CreateConfigurationAsync(BenefitConfigurationRequest r, CancellationToken ct) => api.PostAsync<BenefitConfigurationDto>(PayrollApiClient.Url($"{Base}/configurations"), r, ct);
    public Task<BenefitConfigurationDto> UpdateConfigurationAsync(Guid id, BenefitConfigurationRequest r, CancellationToken ct) => api.PutAsync<BenefitConfigurationDto>(PayrollApiClient.Url($"{Base}/configurations/{id}"), r, ct);
    public Task DeleteConfigurationAsync(Guid id, CancellationToken ct) => api.DeleteAsync(PayrollApiClient.Url($"{Base}/configurations/{id}"), ct);
    public Task<PagedResult<EmployeeBenefitAssociationDto>> EmployeeAssociationsAsync(Guid? employeeId, int p, int s, CancellationToken ct) =>
        api.GetAsync<PagedResult<EmployeeBenefitAssociationDto>>(PayrollApiClient.Url($"{Base}/employee-associations", ("employeeId", employeeId), ("page", p), ("pageSize", s)), ct);
    public Task<EmployeeBenefitAssociationDto> CreateEmployeeAssociationAsync(EmployeeBenefitAssociationRequest r, CancellationToken ct) =>
        api.PostAsync<EmployeeBenefitAssociationDto>(PayrollApiClient.Url($"{Base}/employee-associations"), r, ct);
    public Task<EmployeeBenefitAssociationDto> UpdateEmployeeAssociationAsync(Guid id, EmployeeBenefitAssociationRequest r, CancellationToken ct) =>
        api.PutAsync<EmployeeBenefitAssociationDto>(PayrollApiClient.Url($"{Base}/employee-associations/{id}"), r, ct);
    public Task DeleteEmployeeAssociationAsync(Guid id, CancellationToken ct) =>
        api.DeleteAsync(PayrollApiClient.Url($"{Base}/employee-associations/{id}"), ct);
    public Task<PagedResult<ArlRiskClassDto>> RiskClassesAsync(int p, int s, CancellationToken ct) => api.GetAsync<PagedResult<ArlRiskClassDto>>(PayrollApiClient.Url($"{Base}/arl-risk-classes", ("page", p), ("pageSize", s)), ct);
    public Task<ArlRiskClassDto> CreateRiskClassAsync(ArlRiskClassRequest r, CancellationToken ct) => api.PostAsync<ArlRiskClassDto>(PayrollApiClient.Url($"{Base}/arl-risk-classes"), r, ct);
    public Task<PagedResult<EmployeeArlRiskClassDto>> EmployeeRiskClassesAsync(int p, int s, CancellationToken ct) => api.GetAsync<PagedResult<EmployeeArlRiskClassDto>>(PayrollApiClient.Url($"{Base}/employee-arl-risk-classes", ("page", p), ("pageSize", s)), ct);
    public Task<EmployeeArlRiskClassDto> AssignEmployeeRiskClassAsync(EmployeeArlRiskClassRequest r, CancellationToken ct) => api.PostAsync<EmployeeArlRiskClassDto>(PayrollApiClient.Url($"{Base}/employee-arl-risk-classes"), r, ct);
    public Task DeleteEmployeeRiskClassAsync(Guid id, CancellationToken ct) => api.DeleteAsync(PayrollApiClient.Url($"{Base}/employee-arl-risk-classes/{id}"), ct);
    public Task<BenefitsInitializationDto> InitializeDefaultsAsync(CancellationToken ct) => api.PostAsync<BenefitsInitializationDto>(PayrollApiClient.Url($"{Base}/initialize-defaults"), null, ct);
    public Task<PagedResult<AllowanceConfigurationDto>> AllowancesAsync(int p, int s, CancellationToken ct) => api.GetAsync<PagedResult<AllowanceConfigurationDto>>(PayrollApiClient.Url($"{Base}/allowances", ("page", p), ("pageSize", s)), ct);
    public Task<AllowanceConfigurationDto> CreateAllowanceAsync(AllowanceConfigurationRequest r, CancellationToken ct) => api.PostAsync<AllowanceConfigurationDto>(PayrollApiClient.Url($"{Base}/allowances"), r, ct);
    public Task<AllowanceConfigurationDto> UpdateAllowanceAsync(Guid id, AllowanceConfigurationRequest r, CancellationToken ct) => api.PutAsync<AllowanceConfigurationDto>(PayrollApiClient.Url($"{Base}/allowances/{id}"), r, ct);
    public Task DeleteAllowanceAsync(Guid id, CancellationToken ct) => api.DeleteAsync(PayrollApiClient.Url($"{Base}/allowances/{id}"), ct);
    public Task<EmployeeAllowanceEligibilityDto> AllowanceEligibilityAsync(Guid employeeId, DateOnly? onDate, CancellationToken ct) =>
        api.GetAsync<EmployeeAllowanceEligibilityDto>(PayrollApiClient.Url($"{Base}/allowances/eligibility/{employeeId}", ("onDate", onDate)), ct);
}

public sealed class PayrollSetupApi(PayrollApiClient api, IUserContext me) : IPayrollSetupApi
{
    private string Base => $"companies/{me.RequireCompanyId()}";
    private static string U(string path, params (string, object?)[] q) => PayrollApiClient.Url(path, q);

    private Task<PagedResult<T>> List<T>(string resource, int page, int pageSize, CancellationToken ct, params (string, object?)[] extra) =>
        api.GetAsync<PagedResult<T>>(U($"{Base}/{resource}", [.. extra, ("page", page), ("pageSize", pageSize)]), ct);

    private Task<T> One<T>(string resource, Guid id, CancellationToken ct) => api.GetAsync<T>(U($"{Base}/{resource}/{id}"), ct);
    private Task<T> Create<T>(string resource, object body, CancellationToken ct) => api.PostAsync<T>(U($"{Base}/{resource}"), body, ct);
    private Task<T> Update<T>(string resource, Guid id, object body, CancellationToken ct) => api.PutAsync<T>(U($"{Base}/{resource}/{id}"), body, ct);
    private Task Delete(string resource, Guid id, CancellationToken ct) => api.DeleteAsync(U($"{Base}/{resource}/{id}"), ct);

    public Task<PagedResult<PayScheduleDto>> SchedulesAsync(int page, int pageSize, CancellationToken ct) => List<PayScheduleDto>("pay-schedules", page, pageSize, ct);
    public Task<PayScheduleDto> ScheduleAsync(Guid id, CancellationToken ct) => One<PayScheduleDto>("pay-schedules", id, ct);
    public Task<PayScheduleDto> CreateScheduleAsync(PayScheduleRequest r, CancellationToken ct) => Create<PayScheduleDto>("pay-schedules", r, ct);
    public Task<PayScheduleDto> UpdateScheduleAsync(Guid id, PayScheduleRequest r, CancellationToken ct) => Update<PayScheduleDto>("pay-schedules", id, r, ct);
    public Task DeleteScheduleAsync(Guid id, CancellationToken ct) => Delete("pay-schedules", id, ct);

    public Task<PagedResult<PayrollPeriodDto>> PeriodsAsync(int page, int pageSize, CancellationToken ct) => List<PayrollPeriodDto>("pay-periods", page, pageSize, ct);
    public Task<PayrollPeriodDto> PeriodAsync(Guid id, CancellationToken ct) => One<PayrollPeriodDto>("pay-periods", id, ct);
    public Task<PayrollPeriodDto> CreatePeriodAsync(PayrollPeriodRequest r, CancellationToken ct) => Create<PayrollPeriodDto>("pay-periods", r, ct);
    public Task<PayrollPeriodDto> UpdatePeriodAsync(Guid id, PayrollPeriodRequest r, CancellationToken ct) => Update<PayrollPeriodDto>("pay-periods", id, r, ct);
    public Task DeletePeriodAsync(Guid id, CancellationToken ct) => Delete("pay-periods", id, ct);

    public Task<PagedResult<PayrollItemDefinitionDto>> ItemsAsync(int page, int pageSize, CancellationToken ct) => List<PayrollItemDefinitionDto>("pay-items", page, pageSize, ct);
    public Task<PayrollItemDefinitionDto> ItemAsync(Guid id, CancellationToken ct) => One<PayrollItemDefinitionDto>("pay-items", id, ct);
    public Task<PayrollItemDefinitionDto> CreateItemAsync(PayrollItemDefinitionRequest r, CancellationToken ct) => Create<PayrollItemDefinitionDto>("pay-items", r, ct);
    public Task<PayrollItemDefinitionDto> UpdateItemAsync(Guid id, PayrollItemDefinitionRequest r, CancellationToken ct) => Update<PayrollItemDefinitionDto>("pay-items", id, r, ct);
    public Task DeleteItemAsync(Guid id, CancellationToken ct) => Delete("pay-items", id, ct);

    public Task<PagedResult<PayrollRuleDto>> RulesAsync(string? ruleType, int page, int pageSize, CancellationToken ct) =>
        List<PayrollRuleDto>("payroll-rules", page, pageSize, ct, ("ruleType", ruleType));
    public Task<PayrollRuleDto> RuleAsync(Guid id, CancellationToken ct) => One<PayrollRuleDto>("payroll-rules", id, ct);
    public Task<PayrollRuleDto> CreateRuleAsync(PayrollRuleRequest r, CancellationToken ct) => Create<PayrollRuleDto>("payroll-rules", r, ct);
    public Task<PayrollRuleDto> UpdateRuleAsync(Guid id, PayrollRuleRequest r, CancellationToken ct) => Update<PayrollRuleDto>("payroll-rules", id, r, ct);
    public Task<PayrollRuleDto> PublishRuleAsync(Guid id, CancellationToken ct) => api.PostAsync<PayrollRuleDto>(U($"{Base}/payroll-rules/{id}/publish"), null, ct);
    public Task DeleteRuleAsync(Guid id, CancellationToken ct) => Delete("payroll-rules", id, ct);

    public Task<PagedResult<ExchangeRateDto>> RatesAsync(int page, int pageSize, CancellationToken ct) => List<ExchangeRateDto>("exchange-rates", page, pageSize, ct);
    public Task<ExchangeRateDto> RateAsync(Guid id, CancellationToken ct) => One<ExchangeRateDto>("exchange-rates", id, ct);
    public Task<ExchangeRateDto> CreateRateAsync(ExchangeRateRequest r, CancellationToken ct) => Create<ExchangeRateDto>("exchange-rates", r, ct);
    public Task<ExchangeRateDto> UpdateRateAsync(Guid id, ExchangeRateRequest r, CancellationToken ct) => Update<ExchangeRateDto>("exchange-rates", id, r, ct);
    public Task DeleteRateAsync(Guid id, CancellationToken ct) => Delete("exchange-rates", id, ct);

    public Task<PagedResult<PayrollAdjustmentDto>> AdjustmentsAsync(Guid? periodId, int page, int pageSize, CancellationToken ct) =>
        List<PayrollAdjustmentDto>("adjustments", page, pageSize, ct, ("periodId", periodId));
    public Task<PayrollAdjustmentDto> AdjustmentAsync(Guid id, CancellationToken ct) => One<PayrollAdjustmentDto>("adjustments", id, ct);
    public Task<PayrollAdjustmentDto> CreateAdjustmentAsync(PayrollAdjustmentRequest r, CancellationToken ct) => Create<PayrollAdjustmentDto>("adjustments", r, ct);
    public Task<PayrollAdjustmentDto> UpdateAdjustmentAsync(Guid id, PayrollAdjustmentRequest r, CancellationToken ct) => Update<PayrollAdjustmentDto>("adjustments", id, r, ct);
    public Task DeleteAdjustmentAsync(Guid id, CancellationToken ct) => Delete("adjustments", id, ct);

    public Task<PayrollAdjustmentDto> CreateCommissionAsync(CommissionRequest r, CancellationToken ct) =>
        api.PostAsync<PayrollAdjustmentDto>(U($"{Base}/adjustments/commissions"), r, ct);
    public Task<PayrollAdjustmentDto> UpdateCommissionAsync(Guid id, CommissionRequest r, CancellationToken ct) =>
        api.PutAsync<PayrollAdjustmentDto>(U($"{Base}/adjustments/commissions/{id}"), r, ct);
    public Task<PayrollAdjustmentDto> CreateHolidayPremiumAsync(HolidayPremiumRequest r, CancellationToken ct) =>
        api.PostAsync<PayrollAdjustmentDto>(U($"{Base}/adjustments/holiday-premiums"), r, ct);
    public async Task<IReadOnlyList<PublicHolidayDto>> HolidaysAsync(int year, int month, CancellationToken ct) =>
        await api.GetAsync<List<PublicHolidayDto>>(U($"{Base}/public-holidays", ("year", year), ("month", month)), ct);
    public Task<PublicHolidayDto> CreateHolidayAsync(PublicHolidayRequest r, CancellationToken ct) => Create<PublicHolidayDto>("public-holidays", r, ct);
    public async Task<IReadOnlyList<PublicHolidayDto>> DeleteHolidayAsync(Guid id, CancellationToken ct)
    {
        await api.DeleteAsync(U($"{Base}/public-holidays/{id}"), ct);
        // Return empty list; caller will refresh if needed
        return [];
    }

    public async Task<IReadOnlyList<PublicHolidayDto>> SyncCalendarAsync(int year, int month, CancellationToken ct) =>
        await api.PostAsync<List<PublicHolidayDto>>(U($"{Base}/public-holidays/sync-calendar", ("year", year), ("month", month)), null, ct);

    public Task<PagedResult<VacationEntitlementConfigurationDto>> VacationEntitlementConfigurationsAsync(int page, int pageSize, CancellationToken ct) =>
        List<VacationEntitlementConfigurationDto>("vacation-entitlements", page, pageSize, ct);
    public Task<VacationEntitlementConfigurationDto> VacationEntitlementConfigurationAsync(Guid id, CancellationToken ct) =>
        One<VacationEntitlementConfigurationDto>("vacation-entitlements", id, ct);
    public Task<VacationEntitlementConfigurationDto> CreateVacationEntitlementConfigurationAsync(CreateVacationEntitlementConfigurationRequest r, CancellationToken ct) =>
        Create<VacationEntitlementConfigurationDto>("vacation-entitlements", r, ct);
    public Task<VacationEntitlementConfigurationDto> UpdateVacationEntitlementConfigurationAsync(Guid id, UpdateVacationEntitlementConfigurationRequest r, CancellationToken ct) =>
        Update<VacationEntitlementConfigurationDto>("vacation-entitlements", id, r, ct);
    public Task DeleteVacationEntitlementConfigurationAsync(Guid id, CancellationToken ct) =>
        Delete("vacation-entitlements", id, ct);
}

public interface IStatutoryPayrollApi
{
    Task<StatutoryConfigurationDto> ConfigurationAsync(CancellationToken ct);
    Task<StatutoryReadinessDto> ReadinessAsync(DateOnly asOf, CancellationToken ct);
    Task<StatutoryConfigurationDto> EnableAsync(EnableStatutoryPayrollRequest request, CancellationToken ct);
    Task<StatutoryConfigurationDto> DisableAsync(CancellationToken ct);
    Task<PagedResult<ContributionBaseClassificationDto>> ClassificationsAsync(Guid? itemDefinitionId, int page, int pageSize, CancellationToken ct);
    Task<ContributionBaseClassificationDto> CreateClassificationAsync(ContributionBaseClassificationRequest request, CancellationToken ct);
    Task DeactivateClassificationAsync(Guid id, CancellationToken ct);
}

public sealed class StatutoryPayrollApi(PayrollApiClient api, IUserContext me) : IStatutoryPayrollApi
{
    private string Base => $"companies/{me.RequireCompanyId()}/statutory-payroll";

    public Task<StatutoryConfigurationDto> ConfigurationAsync(CancellationToken ct) =>
        api.GetAsync<StatutoryConfigurationDto>(PayrollApiClient.Url(Base), ct);

    public Task<StatutoryReadinessDto> ReadinessAsync(DateOnly asOf, CancellationToken ct) =>
        api.GetAsync<StatutoryReadinessDto>(PayrollApiClient.Url($"{Base}/readiness", ("asOf", asOf)), ct);

    public Task<StatutoryConfigurationDto> EnableAsync(EnableStatutoryPayrollRequest request, CancellationToken ct) =>
        api.PostAsync<StatutoryConfigurationDto>(PayrollApiClient.Url($"{Base}/enable"), request, ct);

    public Task<StatutoryConfigurationDto> DisableAsync(CancellationToken ct) =>
        api.PostAsync<StatutoryConfigurationDto>(PayrollApiClient.Url($"{Base}/disable"), null, ct);

    public Task<PagedResult<ContributionBaseClassificationDto>> ClassificationsAsync(
        Guid? itemDefinitionId, int page, int pageSize, CancellationToken ct) =>
        api.GetAsync<PagedResult<ContributionBaseClassificationDto>>(
            PayrollApiClient.Url($"{Base}/contribution-base-classifications",
                ("itemDefinitionId", itemDefinitionId), ("page", page), ("pageSize", pageSize)), ct);

    public Task<ContributionBaseClassificationDto> CreateClassificationAsync(
        ContributionBaseClassificationRequest request, CancellationToken ct) =>
        api.PostAsync<ContributionBaseClassificationDto>(
            PayrollApiClient.Url($"{Base}/contribution-base-classifications"), request, ct);

    public Task DeactivateClassificationAsync(Guid id, CancellationToken ct) =>
        api.DeleteAsync(PayrollApiClient.Url($"{Base}/contribution-base-classifications/{id}"), ct);
}

public interface IPayrollRunApi
{
    Task<PagedResult<PayrollRunDto>> RunsAsync(PayrollRunStatus? status, Guid? periodId, int page, int pageSize, CancellationToken ct);
    Task<PayrollRunDto> RunAsync(Guid id, CancellationToken ct);
    Task<PayrollRunDto> CreateAsync(CreatePayrollRunRequest request, CancellationToken ct);
    Task<PayrollRunDto> CommandAsync(Guid id, string command, string? comment, CancellationToken ct);
    Task<PagedResult<PayrollLineDto>> LinesAsync(Guid id, int page, int pageSize, CancellationToken ct);
    Task<IReadOnlyList<ApprovalDto>> ApprovalsAsync(Guid id, CancellationToken ct);
}

public sealed class PayrollRunApi(PayrollApiClient api, IUserContext me) : IPayrollRunApi
{
    // Commands the API exposes as POST /payroll-runs/{id}/{command}.
    private static readonly HashSet<string> Commands = ["calculate", "submit", "approve", "reject", "close", "cancel", "reopen"];

    private string Base => $"companies/{me.RequireCompanyId()}/payroll-runs";

    public Task<PagedResult<PayrollRunDto>> RunsAsync(PayrollRunStatus? status, Guid? periodId, int page, int pageSize, CancellationToken ct) =>
        api.GetAsync<PagedResult<PayrollRunDto>>(PayrollApiClient.Url(Base, ("status", status), ("periodId", periodId), ("page", page), ("pageSize", pageSize)), ct);

    public Task<PayrollRunDto> RunAsync(Guid id, CancellationToken ct) => api.GetAsync<PayrollRunDto>(PayrollApiClient.Url($"{Base}/{id}"), ct);
    public Task<PayrollRunDto> CreateAsync(CreatePayrollRunRequest request, CancellationToken ct) => api.PostAsync<PayrollRunDto>(PayrollApiClient.Url(Base), request, ct);

    public Task<PayrollRunDto> CommandAsync(Guid id, string command, string? comment, CancellationToken ct)
    {
        if (!Commands.Contains(command))
        {
            throw new ArgumentOutOfRangeException(nameof(command), command, "Unknown payroll run command.");
        }

        return api.PostAsync<PayrollRunDto>(PayrollApiClient.Url($"{Base}/{id}/{command}"), new ApprovalCommandRequest(comment), ct);
    }

    public Task<PagedResult<PayrollLineDto>> LinesAsync(Guid id, int page, int pageSize, CancellationToken ct) =>
        api.GetAsync<PagedResult<PayrollLineDto>>(PayrollApiClient.Url($"{Base}/{id}/lines", ("page", page), ("pageSize", pageSize)), ct);

    public Task<IReadOnlyList<ApprovalDto>> ApprovalsAsync(Guid id, CancellationToken ct) =>
        api.GetAsync<IReadOnlyList<ApprovalDto>>(PayrollApiClient.Url($"{Base}/{id}/approvals"), ct);
}

public interface IOperationsApi
{
    Task<VacationBalanceDto> VacationBalanceAsync(Guid employeeId, DateOnly? asOfDate, CancellationToken ct);
    Task<PagedResult<VacationTransactionDto>> VacationTransactionsAsync(Guid employeeId, int page, int pageSize, CancellationToken ct);
    Task<VacationTransactionDto> RecordUsageAsync(Guid employeeId, VacationUsageRequest r, CancellationToken ct);
    Task<VacationTransactionDto> AdjustVacationAsync(Guid employeeId, VacationAdjustmentRequest r, CancellationToken ct);
    Task<VacationTransactionDto> AccrueVacationAsync(Guid employeeId, AccrueVacationRequest r, CancellationToken ct);

    Task<PayStubDto> GeneratePayStubAsync(GeneratePayStubRequest r, CancellationToken ct);
    Task<PagedResult<PayStubDto>> PayStubsAsync(Guid employeeId, int page, int pageSize, CancellationToken ct);
    Task<PayStubDto> PayStubAsync(Guid id, CancellationToken ct);
    Task<ApiFile> DownloadPayStubAsync(Guid id, CancellationToken ct);

    Task<CostSummaryDto> CostsAsync(Guid periodId, string currency, CancellationToken ct);
    Task<RepresentativeReportDto> ByRepresentativeAsync(Guid periodId, string currency, CancellationToken ct);
    Task<PayrollReportDto> PayrollReportAsync(string reportType, Guid periodId, string? currency, Guid? employeeId, Guid? teamId, CancellationToken ct);
    Task<ApiFile> ExportPayrollReportAsync(string reportType, Guid periodId, string? currency, Guid? employeeId, Guid? teamId, string format, CancellationToken ct);
    Task<ApiFile> ExportCostsAsync(Guid periodId, string currency, CancellationToken ct);
    Task<PagedResult<AuditEventDto>> AuditAsync(DateTime? from, DateTime? to, string? entityType, int page, int pageSize, CancellationToken ct);
}

public sealed class OperationsApi(PayrollApiClient api, IUserContext me) : IOperationsApi
{
    private string Base => $"companies/{me.RequireCompanyId()}";
    private static string U(string path, params (string, object?)[] q) => PayrollApiClient.Url(path, q);
    public Task<PayrollReportDto> PayrollReportAsync(string reportType, Guid periodId, string? currency, Guid? employeeId, Guid? teamId, CancellationToken ct) =>
        api.GetAsync<PayrollReportDto>(U($"{Base}/reports/{reportType}", ("periodId", periodId), ("currency", currency), ("employeeId", employeeId), ("teamId", teamId)), ct);

    public Task<ApiFile> ExportPayrollReportAsync(string reportType, Guid periodId, string? currency, Guid? employeeId, Guid? teamId, string format, CancellationToken ct) =>
        api.GetFileAsync(U($"{Base}/reports/{reportType}/export",
            ("periodId", periodId), ("currency", currency), ("employeeId", employeeId), ("teamId", teamId), ("format", format)), ct);

    public Task<VacationBalanceDto> VacationBalanceAsync(Guid e, DateOnly? asOfDate, CancellationToken ct) =>
        api.GetAsync<VacationBalanceDto>(U($"{Base}/employees/{e}/vacation", ("asOf", asOfDate)), ct);
    public Task<PagedResult<VacationTransactionDto>> VacationTransactionsAsync(Guid e, int page, int pageSize, CancellationToken ct) =>
        api.GetAsync<PagedResult<VacationTransactionDto>>(U($"{Base}/employees/{e}/vacation/transactions", ("page", page), ("pageSize", pageSize)), ct);
    public Task<VacationTransactionDto> RecordUsageAsync(Guid e, VacationUsageRequest r, CancellationToken ct) => api.PostAsync<VacationTransactionDto>(U($"{Base}/employees/{e}/vacation/usage"), r, ct);
    public Task<VacationTransactionDto> AdjustVacationAsync(Guid e, VacationAdjustmentRequest r, CancellationToken ct) => api.PostAsync<VacationTransactionDto>(U($"{Base}/employees/{e}/vacation/adjustments"), r, ct);
    public Task<VacationTransactionDto> AccrueVacationAsync(Guid e, AccrueVacationRequest r, CancellationToken ct) => api.PostAsync<VacationTransactionDto>(U($"{Base}/employees/{e}/vacation/accruals"), r, ct);

    public Task<PayStubDto> GeneratePayStubAsync(GeneratePayStubRequest r, CancellationToken ct) => api.PostAsync<PayStubDto>(U($"{Base}/pay-stubs"), r, ct);
    public Task<PagedResult<PayStubDto>> PayStubsAsync(Guid e, int page, int pageSize, CancellationToken ct) =>
        api.GetAsync<PagedResult<PayStubDto>>(U($"{Base}/employees/{e}/pay-stubs", ("page", page), ("pageSize", pageSize)), ct);
    public Task<PayStubDto> PayStubAsync(Guid id, CancellationToken ct) => api.GetAsync<PayStubDto>(U($"{Base}/pay-stubs/{id}"), ct);
    public Task<ApiFile> DownloadPayStubAsync(Guid id, CancellationToken ct) => api.GetFileAsync(U($"{Base}/pay-stubs/{id}/download"), ct);

    public Task<CostSummaryDto> CostsAsync(Guid periodId, string currency, CancellationToken ct) =>
        api.GetAsync<CostSummaryDto>(U($"{Base}/reports/payroll-costs", ("periodId", periodId), ("currency", currency)), ct);
    public Task<RepresentativeReportDto> ByRepresentativeAsync(Guid periodId, string currency, CancellationToken ct) =>
        api.GetAsync<RepresentativeReportDto>(U($"{Base}/reports/by-representative", ("periodId", periodId), ("currency", currency)), ct);
    public Task<ApiFile> ExportCostsAsync(Guid periodId, string currency, CancellationToken ct) =>
        api.GetFileAsync(U($"{Base}/reports/payroll-costs/export", ("periodId", periodId), ("currency", currency), ("format", "csv")), ct);
    public Task<PagedResult<AuditEventDto>> AuditAsync(DateTime? from, DateTime? to, string? entityType, int page, int pageSize, CancellationToken ct) =>
        api.GetAsync<PagedResult<AuditEventDto>>(U($"{Base}/audit-events", ("from", from), ("to", to), ("entityType", entityType), ("page", page), ("pageSize", pageSize)), ct);
}
