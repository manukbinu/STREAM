using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.LoginPage;

/// <summary>What the sign-in page says and shows, for the administrator's screen. The empty page, when nothing has been said yet.</summary>
public sealed record GetLoginPageQuery : IQuery<LoginPageView>;

internal sealed class GetLoginPageHandler(IAdministrationDb db) : IHandler<GetLoginPageQuery, LoginPageView>
{
    public async Task<Result<LoginPageView>> HandleAsync(GetLoginPageQuery request, CancellationToken cancellationToken) =>
        await LoginPageViews.ReadAsync(db, cancellationToken);
}
