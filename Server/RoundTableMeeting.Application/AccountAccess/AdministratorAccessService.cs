using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.Application.AccountAccess;

/// <inheritdoc/>
public sealed class AdministratorAccessService(IUserAccountRepository repository, ICurrentUserContext currentUser)
    : IAdministratorAccessService, IScopedDependency<IAdministratorAccessService>
{
    /// <inheritdoc/>
    public async Task<bool> IsAdministratorAsync(CancellationToken cancellationToken = default)
        => currentUser.IsAuthenticated && currentUser.UserId is { } id
            && await repository.FindByIdAsync(id, cancellationToken) is { IsAdmin: true };
}
