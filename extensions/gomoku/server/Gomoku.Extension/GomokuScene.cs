using System.Text.Json;
using RoundTableMeeting.Scene.Sdk;

namespace Gomoku.Extension;

public sealed class GomokuScene : ISceneExtension
{
    private GameStore store = null!;
    public IReadOnlyList<SceneTool> Tools { get; } =
    [
        new("gomoku_read", "按需核对当前棋局、双方、棋步和版本。", JsonSerializer.SerializeToElement(new
        { type="object", properties=new {}, additionalProperties=false })),
        new("gomoku_resign", "执棋者本人投降，立即结束当前对局，对手获胜。", JsonSerializer.SerializeToElement(new
        {
            type="object", properties=new { expectedRevision=new { type="integer", minimum=0 } },
            required=new[] { "expectedRevision" }, additionalProperties=false
        })),
        new("gomoku_move", "按当前版本落一子。左上为 (1,1)，向右 x 增大，向下 y 增大。", JsonSerializer.SerializeToElement(new
        {
            type="object", properties=new {
                operationId=new { type="string", format="uuid" }, expectedRevision=new { type="integer", minimum=0 },
                x=new { type="integer", minimum=1, maximum=15 }, y=new { type="integer", minimum=1, maximum=15 }
            }, required=new[] { "operationId","expectedRevision","x","y" }, additionalProperties=false
        }))
    ];

    public void Initialize(string root) => store = new GameStore(root);

    public object Invoke(SceneContext context, string action, JsonElement input) => GameSnapshot.From(action switch
    {
        "gomoku_read" => store.Read(context.Room, context.Generation),
        "gomoku_seat" => SeatPlayer(context, input),
        "gomoku_unseat" => LeaveSeat(context, input),
        "gomoku_start" => Start(context),
        "gomoku_reset" => Reset(context, Number(input,"expectedRevision")),
        "gomoku_resign" => Resign(context, Number(input,"expectedRevision")),
        "gomoku_move" => store.Move(context, Id(input,"operationId"), Number(input,"expectedRevision"), Number(input,"x"), Number(input,"y")),
        _ => throw new ArgumentException("未知五子棋动作。")
    }, context.Generation);

    private static Guid Id(JsonElement input, string name) =>
        input.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.String &&
        field.TryGetGuid(out var id) && id != Guid.Empty ? id : throw new ArgumentException($"缺少有效的 {name}。");

    private static int Number(JsonElement input, string name) =>
        input.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.Number &&
        field.TryGetInt32(out var value) ? value : throw new ArgumentException($"{name} 必须是整数。");

    private static SceneMember[] MembersForSetup(SceneContext context)
    {
        var joined = context.GetMembers().Where(m => m.MembershipState == SceneMembershipState.Joined).ToArray();
        if (!joined.Any(m => m.ParticipantId == context.Actor && m.Type == SceneMemberType.Human))
            throw new ArgumentException("需要当前房间的人类参会者操作。");
        return joined;
    }

    private Game SeatPlayer(SceneContext context, JsonElement input)
    {
        var id = Id(input,"participantId");
        var color = input.TryGetProperty("color", out var field) && field.ValueKind == JsonValueKind.String ? field.GetString() : null;
        if (color is not ("black" or "white")) throw new ArgumentException("请选择黑方或白方。");
        return store.Change(context.Room, context.Generation, (game, _, _) =>
        {
            var joined = MembersForSetup(context);
            if (game.Phase != "setup") throw new ArgumentException("开局后棋位已锁定。");
            var member = joined.SingleOrDefault(m => m.ParticipantId == id);
            if (member == null || (id != context.Actor && member.Type != SceneMemberType.Agent))
                throw new ArgumentException("只能选择自己或在会 AI。");
            if ((color == "black" ? game.Black : game.White) != null) throw new ArgumentException("该棋位已有人。");
            if (game.Black?.ParticipantId == id || game.White?.ParticipantId == id) throw new ArgumentException("该成员已经入场。");
            var seat = new Seat(id, member.DisplayName);
            if (color == "black") game.Black = seat;
            else game.White = seat;
            return true;
        });
    }

    private Game LeaveSeat(SceneContext context, JsonElement input)
    {
        var player = Id(input, "participantId");
        var revision = Number(input, "expectedRevision");
        return store.Change(context.Room, context.Generation, (game, _, _) =>
        {
            var members = MembersForSetup(context);
            if (game.Phase != "setup") throw new ArgumentException("开局后棋位已锁定。");
            if (game.Revision != revision) throw new ArgumentException("棋位已变化，请重新选择。");
            if (player != context.Actor && !members.Any(m => m.ParticipantId == player && m.Type == SceneMemberType.Agent))
                throw new ArgumentException("只能退出自己的棋位或移出在会 AI。");
            if (game.Black?.ParticipantId == player) game.Black = null;
            else if (game.White?.ParticipantId == player) game.White = null;
            else throw new ArgumentException("该成员未入座。");
            return true;
        });
    }

    private Game Start(SceneContext context) => store.Change(context.Room, context.Generation, (game, _, _) =>
    {
        var members = MembersForSetup(context);
        if (game.Phase != "setup") return false;
        if (!members.Any(m => m.ParticipantId == game.Black?.ParticipantId) ||
            !members.Any(m => m.ParticipantId == game.White?.ParticipantId))
            throw new ArgumentException("双方均须入场。");
        game.Phase = "playing";
        game.Turn = "black";
        return true;
    }, context.Agents);

    private Game Resign(SceneContext context, int revision) => store.Change(context.Room, context.Generation, (game, db, tx) =>
    {
        if (game.Phase != "playing" || game.Revision != revision)
            throw new ArgumentException("只能在当前对局中投降，请刷新棋局。");
        if (game.Black?.ParticipantId == context.Actor) game.Resigned = "black";
        else if (game.White?.ParticipantId == context.Actor) game.Resigned = "white";
        else throw new ArgumentException("只有本局棋手可以投降。");
        game.Result = game.Resigned == "black" ? "white" : "black";
        game.Phase = "finished";
        game.Turn = null;
        using var clear = GameStore.Command(db, tx,
            "DELETE FROM game_events WHERE room=$r AND generation=$g AND actionable=1",
            ("$r",context.Room), ("$g",context.Generation));
        clear.ExecuteNonQuery();
        return true;
    }, context.Agents);

    private Game Reset(SceneContext context, int revision) => store.Change(context.Room, context.Generation, (game, db, tx) =>
    {
        MembersForSetup(context);
        if (game.Phase != "finished" || game.Revision != revision)
            throw new ArgumentException("只能从当前终局返回开局，请刷新棋局。");
        using var clear = GameStore.Command(db, tx,
            "DELETE FROM moves WHERE room=$r AND generation=$g; DELETE FROM game_events WHERE room=$r AND generation=$g AND actionable=1",
            ("$r",context.Room), ("$g",context.Generation));
        clear.ExecuteNonQuery();
        game.Phase = "setup";
        game.Black = game.White = null;
        game.Turn = game.Result = game.Resigned = null;
        game.Moves.Clear();
        game.Lines.Clear();
        return true;
    });

    public void Notify(SceneNotice notice)
    {
        if (notice.Kind is "enter" or "memberJoined") store.Welcome(notice);
        if (notice.Kind == "roomDeleted") store.DeleteRoom(notice.Room);
        if (notice.Kind == "memberLeft" && notice.Member is Guid member)
            store.Change(notice.Room, notice.Generation, (game, _, _) =>
            {
                if (game.Phase != "setup") return false;
                if (game.Black?.ParticipantId == member) game.Black = null;
                else if (game.White?.ParticipantId == member) game.White = null;
                else return false;
                return true;
            });
    }

    public IReadOnlyList<SceneDelivery> Pending() => store.Pending();
    public void Acknowledge(Guid eventId) => store.Acknowledge(eventId);
    public void Dispose() { }
}
