using System.Text.Json;
using RoundTableMeeting.RoomChat.Repository.Sqlite.Database;

namespace RoundTableMeeting.RoomChat.Extension;

public sealed partial class MeetingScene
{
    /// <summary>查询仍依赖场景投递规则的公屏消息，供站点卸载前核实。</summary>
    /// <returns>按场景标识分组的待投递消息数。</returns>
    public Dictionary<string, int> PendingPolicyCounts()
    {
        using var db = database.Open();
        return db.Set<MeetingDispatch>().Where(job => job.RoutingJson != null)
            .Select(job => job.RoutingJson!).AsEnumerable()
            .GroupBy(json => JsonSerializer.Deserialize<RoutingSnapshot>(json)!.PolicyId)
            .ToDictionary(group => group.Key, group => group.Count());
    }
}
