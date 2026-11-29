namespace RoundTableMeeting.Abstraction.Services;

public interface IMeetingFileTransferLease : IDisposable
{
    CancellationToken CancellationToken { get; }
}
