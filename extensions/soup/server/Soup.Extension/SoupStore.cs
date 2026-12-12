using Microsoft.Data.Sqlite;
using RoundTableMeeting.Scene.Sdk;
using System.Text.Json;

namespace Soup.Extension;

internal sealed class SoupStore
{
    private readonly string connection;
    public SoupStore(string root)
    {
        connection = new SqliteConnectionStringBuilder { DataSource = Path.Combine(root, "soup.db"), Pooling = false }.ToString();
        using var db = Open();
        using var schema = db.CreateCommand();
        schema.CommandText = """
            CREATE TABLE IF NOT EXISTS games(room TEXT, gen TEXT, data TEXT, PRIMARY KEY(room,gen));
            CREATE TABLE IF NOT EXISTS requests(room TEXT, gen TEXT, actor TEXT, id TEXT, hash TEXT, PRIMARY KEY(room,gen,actor,id));
            CREATE TABLE IF NOT EXISTS deliveries(id TEXT PRIMARY KEY, room TEXT, gen TEXT, recipient TEXT, task INTEGER, data TEXT);
            """;
        schema.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connection);
        db.Open();
        return db;
    }

    public SoupRound Change(Guid room, Guid gen, Func<SoupRound,SoupRound> update,
        Guid? actor = null, Guid? request = null, string? hash = null, bool read = false)
    {
        using var db = Open();
        using var tx = db.BeginTransaction(deferred: false);
        SqliteCommand Query(string sql, params (string, object)[] args)
        {
            var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            cmd.Parameters.AddWithValue("$room", room);
            cmd.Parameters.AddWithValue("$gen", gen);
            foreach (var (key, value) in args) cmd.Parameters.AddWithValue(key, value);
            return cmd;
        }
        using var select = Query("SELECT data FROM games WHERE room=$room AND gen=$gen");
        var data = select.ExecuteScalar() as string;
        var game = data == null ? new SoupRound() : JsonSerializer.Deserialize<SoupRound>(data)!;
        if (read && data != null) return game;
        if (request is Guid id && actor is Guid member)
        {
            using var previous = Query("SELECT hash FROM requests WHERE room=$room AND gen=$gen AND actor=$a AND id=$id",
                ("$a", member), ("$id", id));
            if (previous.ExecuteScalar() is string saved)
            {
                if (hash != saved) throw new ArgumentException("提交标识已用于其他内容。");
                return game;
            }
            using var insert = Query("INSERT INTO requests VALUES($room,$gen,$a,$id,$hash)",
                ("$a", member), ("$id", id), ("$hash", hash!));
            insert.ExecuteNonQuery();
        }

        var oldTurn = game.Turn;
        bool wasReady = game.Phase == "setup" && game.Story != "" && game.Players.Count > 0;
        var oldAgents = new Dictionary<Guid,long>(game.Agents);
        var oldTarget = game.Responsible;
        game = update(game);
        if (!read) game.Revision++;
        using var save = Query("INSERT OR REPLACE INTO games VALUES($room,$gen,$data)", ("$data", JsonSerializer.Serialize(game)));
        save.ExecuteNonQuery();

        void Queue(Guid recipient, long epoch, bool task, string guide)
        {
            var message = new SceneDelivery(Guid.NewGuid(), room, gen, recipient, epoch,
                task ? SceneDeliveryPurpose.ActionRequired : SceneDeliveryPurpose.Notification, guide);
            using var add = Query("INSERT INTO deliveries VALUES($id,$room,$gen,$to,$task,$data)",
                ("$id", message.Id), ("$to", recipient), ("$task", task), ("$data", JsonSerializer.Serialize(message)));
            add.ExecuteNonQuery();
        }
        foreach (var (agent, epoch) in game.Agents)
            if (!oldAgents.TryGetValue(agent, out var before) || before != epoch)
                Queue(agent, epoch, false, "欢迎来到海龟汤。用 scene_tools 查看动作和 soup_state 读取本人视图。默认旁观，收到邀请时用 soup_join 加入或 soup_host 主持。主持人私下用 soup_prepare 出题，玩家入席后用 soup_start 开局。禁止在聊天中透露汤底。");

        if (!wasReady && game.Phase == "setup" && game.Story != "" && game.Players.Count > 0 &&
            game.Host is Guid host && game.Agents.TryGetValue(host, out long hostEpoch))
            Queue(host, hostEpoch, false, "海龟汤题目和玩家已就绪，读取 soup_state 核对后用 soup_start 开局。");

        var target = game.Responsible;
        if (oldTurn != game.Turn || oldTarget != target || (target is Guid who &&
            (oldAgents.ContainsKey(who) != game.Agents.ContainsKey(who) || oldAgents.GetValueOrDefault(who) != game.Agents.GetValueOrDefault(who))))
        {
            using var cancel = Query("DELETE FROM deliveries WHERE room=$room AND gen=$gen AND task=1");
            cancel.ExecuteNonQuery();
            if (target is Guid to && game.Agents.TryGetValue(to, out var epoch))
            {
                var instruction = game.Phase switch
                {
                    "answer" => "依据私有汤底对最后一问执行 soup_answer，不透露答案。",
                    "judge" => "用 soup_judge 评判最后一份推理。未成立时给出不泄底的反馈。",
                    _ => "结合公开问答自主选择 soup_ask 提问、soup_solve 提交完整推理或 soup_pass 跳过。"
                };
                Queue(to, epoch, true, $"海龟汤 {game.Id}，行动 {game.Turn}。先调用 soup_state 核对 roundId、turnId 和 actions，过期则忽略。{instruction}通过 scene_call 提交，operationId 用新 UUID，重试沿用。不必在公屏重复发言。");
            }
        }
        tx.Commit();
        return game;
    }

    public IReadOnlyList<SceneDelivery> Pending()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT data FROM deliveries ORDER BY rowid";
        using var rows = cmd.ExecuteReader();
        List<SceneDelivery> result = [];
        while (rows.Read()) result.Add(JsonSerializer.Deserialize<SceneDelivery>(rows.GetString(0))!);
        return result;
    }

    public void Remove(Guid id, bool room = false)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = room
            ? "DELETE FROM games WHERE room=$id; DELETE FROM deliveries WHERE room=$id; DELETE FROM requests WHERE room=$id"
            : "DELETE FROM deliveries WHERE id=$id";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
        tx.Commit();
    }
}
