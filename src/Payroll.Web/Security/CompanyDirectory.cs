using Payroll.Web.Api;

namespace Payroll.Web.Security;

/// <summary>Builds the user's selectable companies from /auth/me memberships and the company list (names, country, currency).</summary>
public sealed class CompanyDirectory(IAuthApi auth, ICompanyApi companies, IWebSessionManager sessions)
{
    public async Task<(CurrentUserDto User, List<CompanyOption> Options)> LoadAsync(CancellationToken ct)
    {
        var user = await auth.MeAsync(ct);
        var list = await PagedLookup.AllAsync((p, s) => companies.ListAsync(p, s, ct));

        var options = user.Memberships
            .Select(m => (Membership: m, Company: list.FirstOrDefault(c => c.Id == m.CompanyId)))
            .Where(x => x.Company is { IsActive: true })
            .Select(x => new CompanyOption(x.Company!.Id, x.Company.LegalName, x.Company.CountryCode, x.Company.BaseCurrency, x.Membership.Role))
            .ToList();

        return (user, options);
    }

    public async Task RefreshAsync(WebSession session, CancellationToken ct)
    {
        var (_, options) = await LoadAsync(ct);
        session.Companies = options;
        if (session.SelectedCompanyId is { } selected && options.All(c => c.Id != selected))
        {
            session.SelectedCompanyId = null;
        }

        await sessions.SaveContextAsync(session, ct);
    }
}
