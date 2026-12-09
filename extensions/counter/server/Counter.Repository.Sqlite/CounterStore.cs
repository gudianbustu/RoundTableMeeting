using Counter.Abstraction;
using Counter.Domain;
using Microsoft.Data.Sqlite;

namespace Counter.Repository.Sqlite;

public sealed class CounterStore : ICounterStore
{
    private readonly string connectionString;
    public CounterStore(string root)
    {
        connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(root,"counter.db") }.ToString();
        using var db = Open();
        using var tx = db.BeginTransaction(deferred: false);
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "PRAGMA user_version";
        var version = (long)cmd.ExecuteScalar()!;
        if (version > 2) throw new InvalidOperationException("计数器数据库版本高于当前扩展。");
        if (version == 0)
        {
            using var stream = typeof(CounterStore).Assembly.GetManifestResourceStream("Counter.Initial.sql")
                ?? throw new InvalidOperationException("缺少计数器初始迁移。");
            using var reader = new StreamReader(stream);
            cmd.CommandText = reader.ReadToEnd() + "\nPRAGMA user_version=1;";
            cmd.ExecuteNonQuery();
        }
        if (version < 2)
        {
            cmd.CommandText = """
                CREATE TABLE additions(id TEXT PRIMARY KEY, room TEXT NOT NULL, generation TEXT NOT NULL,
                    actor TEXT NOT NULL, recipient TEXT NOT NULL, epoch INTEGER NOT NULL, amount INTEGER NOT NULL,
                    applied INTEGER NOT NULL, delivered INTEGER NOT NULL);
                CREATE INDEX additions_room ON additions(room);
                PRAGMA user_version=2;
                """;
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }
    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        db.Open();
        return db;
    }
    public long Read(Guid room)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT (SELECT coalesce(max(value),0) FROM increments WHERE room=$room) + (SELECT coalesce(sum(amount),0) FROM additions WHERE room=$room AND applied=1)";
        cmd.Parameters.AddWithValue("$room",room);
        return (long)cmd.ExecuteScalar()!;
    }
    public long Increment(Guid id, Guid room, Guid generation, Guid actor, Guid recipient, long epoch)
    {
        using var db = Open();
        using var tx = db.BeginTransaction(deferred:false);
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO increments(id,room,generation,actor,recipient,epoch,value)
            SELECT $id,$room,$generation,$actor,$recipient,$epoch,coalesce(max(value),0)+1 FROM increments WHERE room=$room
            ON CONFLICT(id) DO NOTHING;
            SELECT value FROM increments WHERE id=$id AND room=$room AND generation=$generation
              AND actor=$actor AND recipient=$recipient AND epoch=$epoch;
            """;
        foreach (var (name,value) in new[] { ("id",id),("room",room),("generation",generation),("actor",actor),("recipient",recipient) })
            cmd.Parameters.AddWithValue("$"+name,value);
        cmd.Parameters.AddWithValue("$epoch",epoch);
        var result = cmd.ExecuteScalar() ?? throw new ArgumentException("操作标识已用于其他请求。");
        tx.Commit();
        return (long)result;
    }
    public void AddOrAssign(Guid id, Guid room, Guid generation, Guid actor, Guid recipient, long epoch, int amount)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO additions VALUES($id,$room,$generation,$actor,$recipient,$epoch,$amount,$direct,$direct)
            ON CONFLICT(id) DO NOTHING;
            SELECT count(*) FROM additions WHERE id=$id AND room=$room AND generation=$generation AND actor=$actor
                AND recipient=$recipient AND amount=$amount;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$room", room);
        cmd.Parameters.AddWithValue("$generation", generation);
        cmd.Parameters.AddWithValue("$actor", actor);
        cmd.Parameters.AddWithValue("$recipient", recipient);
        cmd.Parameters.AddWithValue("$epoch", epoch);
        cmd.Parameters.AddWithValue("$amount", amount);
        cmd.Parameters.AddWithValue("$direct", recipient == Guid.Empty);
        if ((long)cmd.ExecuteScalar()! != 1) throw new ArgumentException("操作标识已用于其他请求。");
    }

    public void Apply(Guid id, Guid room, Guid generation, Guid agent, long epoch)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "UPDATE additions SET applied=1 WHERE id=$id AND room=$room AND generation=$generation AND recipient=$agent AND epoch=$epoch";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$room", room);
        cmd.Parameters.AddWithValue("$generation", generation);
        cmd.Parameters.AddWithValue("$agent", agent);
        cmd.Parameters.AddWithValue("$epoch", epoch);
        if (cmd.ExecuteNonQuery() == 0) throw new ArgumentException("该任务不属于当前 Agent 或场景。");
    }

    public IEnumerable<(Guid Id, Guid Room, Guid Generation, Guid Recipient, long Epoch, int Amount)> Assignments()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT id,room,generation,recipient,epoch,amount FROM additions WHERE delivered=0 ORDER BY rowid LIMIT 128";
        using var rows = cmd.ExecuteReader();
        while (rows.Read()) yield return (rows.GetGuid(0),rows.GetGuid(1),rows.GetGuid(2),rows.GetGuid(3),rows.GetInt64(4),rows.GetInt32(5));
    }

    public IReadOnlyList<Increment> Pending()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT id,room,generation,actor,recipient,epoch,value FROM increments WHERE confirmed=0 ORDER BY rowid LIMIT 128";
        using var rows = cmd.ExecuteReader();
        var result = new List<Increment>();
        while(rows.Read()) result.Add(new(rows.GetGuid(0),rows.GetGuid(1),rows.GetGuid(2),rows.GetGuid(3),rows.GetGuid(4),rows.GetInt64(5),rows.GetInt64(6)));
        return result;
    }
    public void Welcome(Guid room, Guid generation, IReadOnlyDictionary<Guid,long> agents)
    {
        using var db=Open();
        using var tx=db.BeginTransaction();
        foreach (var (member,epoch) in agents)
        {
            using var cmd=db.CreateCommand();
            cmd.Transaction=tx;
            cmd.CommandText="INSERT INTO instructions VALUES($id,$room,$generation,$recipient,$epoch)";
            cmd.Parameters.AddWithValue("$id",Guid.NewGuid());
            cmd.Parameters.AddWithValue("$room",room);
            cmd.Parameters.AddWithValue("$generation",generation);
            cmd.Parameters.AddWithValue("$recipient",member);
            cmd.Parameters.AddWithValue("$epoch",epoch);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }
    public IReadOnlyList<(Guid Id,Guid Room,Guid Generation,Guid Recipient,long Epoch)> Instructions()
    {
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT id,room,generation,recipient,epoch FROM instructions ORDER BY rowid LIMIT 128";
        using var rows=cmd.ExecuteReader();
        var result=new List<(Guid,Guid,Guid,Guid,long)>();
        while(rows.Read()) result.Add((rows.GetGuid(0),rows.GetGuid(1),rows.GetGuid(2),rows.GetGuid(3),rows.GetInt64(4)));
        return result;
    }
    public void Confirm(Guid id) => Execute("UPDATE additions SET delivered=1 WHERE id=$id; UPDATE increments SET confirmed=1 WHERE id=$id; DELETE FROM instructions WHERE id=$id",id);
    public void Delete(Guid room) => Execute("DELETE FROM additions WHERE room=$id; DELETE FROM increments WHERE room=$id; DELETE FROM instructions WHERE room=$id",room);
    private void Execute(string sql, Guid id)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id",id);
        cmd.ExecuteNonQuery();
    }
}
