using System.Text.Json;
using Microsoft.Data.Sqlite;
using RoundTableMeeting.Scene.Sdk;

namespace Meeting.Scene.Extension;

internal sealed class BoardStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly string connectionString;

    public BoardStore(string root)
    {
        connectionString = new SqliteConnectionStringBuilder {
            DataSource = Path.Combine(root, "whiteboard.db"), Pooling = false
        }.ToString();
        using var db = Open();
        using var create = db.CreateCommand();
        create.CommandText = """
            CREATE TABLE IF NOT EXISTS Boards(Room TEXT PRIMARY KEY, State TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS Receipts(
                Room TEXT NOT NULL, Actor TEXT NOT NULL, Operation TEXT NOT NULL,
                Request TEXT NOT NULL, Result TEXT NOT NULL,
                PRIMARY KEY(Room, Actor, Operation));
            """;
        create.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        db.Open();
        return db;
    }

    public void Remove(Guid room)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = "DELETE FROM Receipts WHERE Room=$room; DELETE FROM Boards WHERE Room=$room;";
        command.Parameters.AddWithValue("$room", room);
        command.ExecuteNonQuery();
        tx.Commit();
    }

    public object Invoke(SceneContext context, string action, JsonElement input)
    {
        if (action is not ("board_read" or "board_update")) throw new ArgumentException("未知白板操作。");
        using var db = Open();
        using var tx = db.BeginTransaction(deferred: action == "board_read");
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.Parameters.AddWithValue("$room", context.Room);
        Board Read()
        {
            command.CommandText = "SELECT State FROM Boards WHERE Room=$room";
            return command.ExecuteScalar() is string state ? JsonSerializer.Deserialize<Board>(state, Json)! : new Board();
        }
        if (action == "board_read") return Read();

        var request = BoardRequest.Parse(input);
        var body = JsonSerializer.Serialize(request, Json);
        command.Parameters.AddWithValue("$actor", context.Actor);
        command.Parameters.AddWithValue("$op", request.OperationId);
        command.CommandText = "SELECT Request,Result FROM Receipts WHERE Room=$room AND Actor=$actor AND Operation=$op";
        using (var reader = command.ExecuteReader())
        {
            if (reader.Read())
            {
                if (reader.GetString(0) != body) throw new ArgumentException("此操作标识已用于其他请求。");
                return JsonSerializer.Deserialize<JsonElement>(reader.GetString(1));
            }
        }
        var board = Read();
        var result = board.Apply(context, request);
        if (!result.Accepted) return result;
        command.CommandText = """
            INSERT INTO Boards(Room,State) VALUES($room,$state)
                ON CONFLICT(Room) DO UPDATE SET State=excluded.State;
            INSERT INTO Receipts(Room,Actor,Operation,Request,Result) VALUES($room,$actor,$op,$body,$result);
            """;
        command.Parameters.AddWithValue("$state", JsonSerializer.Serialize(board, Json));
        command.Parameters.AddWithValue("$body", body);
        command.Parameters.AddWithValue("$result", JsonSerializer.Serialize(result, Json));
        command.ExecuteNonQuery();
        tx.Commit();
        context.MarkStateChanged();
        return result;
    }
}
