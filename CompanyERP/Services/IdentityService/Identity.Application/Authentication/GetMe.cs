using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Authentication;

/// <summary>The signed-in user, from the database (not from the token, which holds only an id).</summary>
public sealed record GetMeQuery : IQuery<SignedInUser>;

internal sealed class GetMeHandler(IIdentityDb db, ICurrentUser currentUser) : IHandler<GetMeQuery, SignedInUser>
{
    public async Task<Result<SignedInUser>> HandleAsync(GetMeQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Error.Unauthorized("auth.not_signed_in", "You are not signed in.");
        }

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        return user is null
            ? Error.Unauthorized("auth.not_signed_in", "You are not signed in.")
            : new SignedInUser(user.Id, user.Username, user.DisplayName, user.Email, user.MustChangePassword);
    }
}
