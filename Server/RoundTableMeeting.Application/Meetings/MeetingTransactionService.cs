using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.Application.Meetings;

/// <inheritdoc/>
public sealed class MeetingTransactionService(IMeetingTransactionRepository repository)
    : IMeetingTransactionService, IScopedDependency<IMeetingTransactionService>
{
    /// <inheritdoc/>
    public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default)
        => repository.RunAsync(action, cancellationToken);
}
