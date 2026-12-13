namespace RoundTableMeeting.Market.Worker;

/// <summary>市场插件工作进程的当前存活状态和退出通知。</summary>
internal interface IWorkerStatus
{
    /// <summary>工作进程仍可接受调用。</summary>
    bool IsAlive { get; }
    /// <summary>工作进程意外终止。</summary>
    event Action? Exited;
}
