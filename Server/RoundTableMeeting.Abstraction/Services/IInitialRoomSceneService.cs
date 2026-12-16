namespace RoundTableMeeting.Abstraction.Services;

/// <summary>为创建中的房间登记已加载的初始场景。</summary>
public interface IInitialRoomSceneService
{
    /// <summary>建房事务开始前获取准入，暂停期间拒绝重试。</summary>
    /// <returns>事务结束后释放的租约，暂停期间为空。</returns>
    IDisposable? TryEnterCreation();

    /// <summary>在当前创建事务中登记场景。扩展不可用时返回 false。</summary>
    /// <param name="roomId">正在创建的房间。</param>
    /// <param name="sceneId">房主选择的扩展。</param>
    /// <returns>是否成功登记。</returns>
    bool TryAssign(Guid roomId, string sceneId);
}
