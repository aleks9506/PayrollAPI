using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Services;

namespace Payroll.ApiService.Endpoints;

internal static class AuthEndpoints
{
    public static void MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/auth").WithTags("Authentication");

        g.MapPost("/login", async (LoginRequest request, IAuthService auth, CancellationToken ct) =>
            TypedResults.Ok(await auth.LoginAsync(request, ct))).AllowAnonymous();

        g.MapPost("/refresh", async (RefreshRequest request, IAuthService auth, CancellationToken ct) =>
            TypedResults.Ok(await auth.RefreshAsync(request, ct))).AllowAnonymous();

        g.MapPost("/change-password", async (
            ChangePasswordRequest request, IAuthService auth, CancellationToken ct) =>
        {
            await auth.ChangePasswordAsync(request, ct);
            return TypedResults.NoContent();
        });

        g.MapPost("/logout", async (LogoutRequest request, IAuthService auth, CancellationToken ct) =>
        {
            await auth.RevokeRefreshTokenAsync(request, ct);
            return TypedResults.NoContent();
        });

        g.MapGet("/me", async (IAuthService auth, CancellationToken ct) => TypedResults.Ok(await auth.GetCurrentUserAsync(ct)));
    }
}

internal static class CompanyEndpoints
{
    public static void MapCompanyEndpoints(this RouteGroupBuilder api)
    {
        var companies = api.MapGroup("/companies").WithTags("Companies");

        companies.MapGet("/", async ([AsParameters] PageRequest page, ICompanyService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(page, ct)));
        companies.MapPost("/", async (CompanyRequest request, ICompanyService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(request, ct);
            return TypedResults.Created($"/api/v1/companies/{created.Id}", created);
        });
        companies.MapGet("/{companyId:guid}", async (Guid companyId, ICompanyService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByIdAsync(companyId, ct)));
        companies.MapPut("/{companyId:guid}", async (Guid companyId, CompanyRequest request, ICompanyService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateAsync(companyId, request, ct)));
        companies.MapDelete("/{companyId:guid}", async (Guid companyId, ICompanyService s, CancellationToken ct) =>
        {
            await s.DeactivateAsync(companyId, ct);
            return TypedResults.NoContent();
        });

        var members = companies.MapGroup("/{companyId:guid}/memberships").WithTags("Company memberships");
        members.MapGet("/", async (Guid companyId, [AsParameters] PageRequest page, ICompanyMembershipService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, page, ct)));
        members.MapPost("/", async (Guid companyId, AddMembershipRequest request, ICompanyMembershipService s, CancellationToken ct) =>
        {
            var created = await s.AddUserAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/memberships/{created.UserId}", created);
        });
        members.MapPut("/{userId:guid}", async (Guid companyId, Guid userId, UpdateMembershipRequest request, ICompanyMembershipService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateRoleAsync(companyId, userId, request, ct)));
        members.MapPost("/{userId:guid}/temporary-password", async (
            Guid companyId, Guid userId, ICompanyMembershipService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ResetPasswordAsync(companyId, userId, ct)));
        members.MapDelete("/{userId:guid}", async (Guid companyId, Guid userId, ICompanyMembershipService s, CancellationToken ct) =>
        {
            await s.RemoveUserAsync(companyId, userId, ct);
            return TypedResults.NoContent();
        });
    }
}

internal static class PeopleEndpoints
{
    public static void MapPeopleEndpoints(this RouteGroupBuilder api)
    {
        var employees = api.MapGroup("/companies/{companyId:guid}/employees").WithTags("Employees");
        employees.MapGet("/", async (Guid companyId, [AsParameters] EmployeeFilter filter, [AsParameters] PageRequest page, IEmployeeService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, filter, page, ct)));
        employees.MapPost("/", async (Guid companyId, EmployeeRequest request, IEmployeeService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/employees/{created.Id}", created);
        });
        employees.MapGet("/{employeeId:guid}", async (Guid companyId, Guid employeeId, IEmployeeService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByIdAsync(companyId, employeeId, ct)));
        employees.MapPut("/{employeeId:guid}", async (Guid companyId, Guid employeeId, EmployeeRequest request, IEmployeeService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateAsync(companyId, employeeId, request, ct)));
        employees.MapDelete("/{employeeId:guid}", async (Guid companyId, Guid employeeId, IEmployeeService s, CancellationToken ct) =>
        {
            await s.DeactivateAsync(companyId, employeeId, ct);
            return TypedResults.NoContent();
        });
        employees.MapGet("/{employeeId:guid}/pay-schedule", async (Guid companyId, Guid employeeId, IEmployeeService s, CancellationToken ct) =>
        {
            var schedule = await s.GetCurrentPayScheduleAsync(companyId, employeeId, ct);
            return schedule is null ? Results.NoContent() : Results.Ok(schedule);
        });
        employees.MapPut("/{employeeId:guid}/pay-schedule", async (Guid companyId, Guid employeeId, AssignPayScheduleRequest request, IEmployeeService s, CancellationToken ct) =>
            TypedResults.Ok(await s.AssignPayScheduleAsync(companyId, employeeId, request, ct)));

        var teams = api.MapGroup("/companies/{companyId:guid}/teams").WithTags("Teams");
        teams.MapGet("/", async (Guid companyId, [AsParameters] PageRequest page, ITeamService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, page, ct)));
        teams.MapPost("/", async (Guid companyId, TeamRequest request, ITeamService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/teams/{created.Id}", created);
        });
        teams.MapGet("/{teamId:guid}", async (Guid companyId, Guid teamId, ITeamService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByIdAsync(companyId, teamId, ct)));
        teams.MapPut("/{teamId:guid}", async (Guid companyId, Guid teamId, TeamRequest request, ITeamService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateAsync(companyId, teamId, request, ct)));
        teams.MapDelete("/{teamId:guid}", async (Guid companyId, Guid teamId, ITeamService s, CancellationToken ct) =>
        {
            await s.DeactivateAsync(companyId, teamId, ct);
            return TypedResults.NoContent();
        });

        var reps = api.MapGroup("/companies/{companyId:guid}/representatives").WithTags("Representatives");
        reps.MapGet("/", async (Guid companyId, [AsParameters] PageRequest page, IRepresentativeService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, page, ct)));
        reps.MapPost("/", async (Guid companyId, RepresentativeRequest request, IRepresentativeService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/representatives/{created.Id}", created);
        });
        reps.MapGet("/{representativeId:guid}", async (Guid companyId, Guid representativeId, IRepresentativeService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByIdAsync(companyId, representativeId, ct)));
        reps.MapPut("/{representativeId:guid}", async (Guid companyId, Guid representativeId, RepresentativeRequest request, IRepresentativeService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateAsync(companyId, representativeId, request, ct)));
        reps.MapDelete("/{representativeId:guid}", async (Guid companyId, Guid representativeId, IRepresentativeService s, CancellationToken ct) =>
        {
            await s.DeactivateAsync(companyId, representativeId, ct);
            return TypedResults.NoContent();
        });

        var departments = api.MapGroup("/companies/{companyId:guid}/departments").WithTags("Departments");
        departments.MapGet("/", async (Guid companyId, [AsParameters] PageRequest page, IDepartmentService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, page, ct)));
        departments.MapPost("/", async (Guid companyId, DepartmentRequest request, IDepartmentService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/departments/{created.Id}", created);
        });
        departments.MapGet("/{departmentId:guid}", async (Guid companyId, Guid departmentId, IDepartmentService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByIdAsync(companyId, departmentId, ct)));
        departments.MapPut("/{departmentId:guid}", async (Guid companyId, Guid departmentId, DepartmentRequest request, IDepartmentService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateAsync(companyId, departmentId, request, ct)));
        departments.MapPost("/{departmentId:guid}/activate", async (Guid companyId, Guid departmentId, IDepartmentService s, CancellationToken ct) =>
        {
            await s.ActivateAsync(companyId, departmentId, ct);
            return TypedResults.NoContent();
        });
        departments.MapDelete("/{departmentId:guid}", async (Guid companyId, Guid departmentId, IDepartmentService s, CancellationToken ct) =>
        {
            await s.DeactivateAsync(companyId, departmentId, ct);
            return TypedResults.NoContent();
        });

        var schedules = api.MapGroup("/companies/{companyId:guid}/pay-schedules").WithTags("Pay schedules");
        schedules.MapGet("/", async (Guid companyId, [AsParameters] PageRequest page, IPayScheduleService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, page, ct)));
        schedules.MapPost("/", async (Guid companyId, PayScheduleRequest request, IPayScheduleService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/pay-schedules/{created.Id}", created);
        });
        schedules.MapGet("/{scheduleId:guid}", async (Guid companyId, Guid scheduleId, IPayScheduleService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByIdAsync(companyId, scheduleId, ct)));
        schedules.MapPut("/{scheduleId:guid}", async (Guid companyId, Guid scheduleId, PayScheduleRequest request, IPayScheduleService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateAsync(companyId, scheduleId, request, ct)));
        schedules.MapDelete("/{scheduleId:guid}", async (Guid companyId, Guid scheduleId, IPayScheduleService s, CancellationToken ct) =>
        {
            await s.DeactivateAsync(companyId, scheduleId, ct);
            return TypedResults.NoContent();
        });
    }
}
