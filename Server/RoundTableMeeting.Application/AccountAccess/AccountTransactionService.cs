using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.Application.AccountAccess;

/// <inheritdoc/>
public sealed class AccountTransactionService(IAccountTransactionRepository repository)
    : IAccountTransactionService, IScopedDependency<IAccountTransactionService>
{
    /// <inheritdoc/>
    public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default)
        => repository.RunAsync(action, cancellationToken);
}
