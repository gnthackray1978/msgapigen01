#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Api.DriveExports;

// Private local state, separate from the genealogy database. One API instance per data directory.
public sealed class ExportStore
{
    public string DirectoryPath { get; }
    private readonly string _connectionString;
    public ExportStore(DriveExportOptions options)
    {
        DirectoryPath = options.DataDirectory;
        Directory.CreateDirectory(DirectoryPath);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(DirectoryPath, "exports.sqlite") }.ToString();
        using var db = Open();
        Execute(db, """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS Connections (Owner TEXT PRIMARY KEY, Payload TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS OAuth (Hash TEXT PRIMARY KEY, Payload TEXT NOT NULL, Expires TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS Jobs (Id TEXT PRIMARY KEY, Owner TEXT NOT NULL, RequestId TEXT NOT NULL,
                Status TEXT NOT NULL, Created TEXT NOT NULL, Payload TEXT NOT NULL, UNIQUE(Owner,RequestId));
            """);
    }

    private SqliteConnection Open() { var db = new SqliteConnection(_connectionString); db.Open(); return db; }
    private static void Execute(SqliteConnection db, string sql, params (string, object?)[] args)
    {
        using var cmd = Command(db, sql, args); cmd.ExecuteNonQuery();
    }
    private static SqliteCommand Command(SqliteConnection db, string sql, params (string, object?)[] args)
    {
        var cmd = db.CreateCommand(); cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }
    private static T? Read<T>(SqliteConnection db, string sql, params (string, object?)[] args) where T : class
    {
        using var cmd = Command(db, sql, args);
        return cmd.ExecuteScalar() is string json ? JsonSerializer.Deserialize<T>(json) : null;
    }
    public DriveConnection? Connection(string owner)
    {
        using var db = Open(); return Read<DriveConnection>(db, "SELECT Payload FROM Connections WHERE Owner=$owner", ("$owner", owner));
    }
    public void SaveConnection(DriveConnection connection)
    {
        using var db = Open(); Execute(db, "INSERT OR REPLACE INTO Connections VALUES($owner,$payload)",
            ("$owner", connection.Owner), ("$payload", JsonSerializer.Serialize(connection)));
    }
    public void Disconnect(string owner)
    {
        using var db = Open(); Execute(db, "DELETE FROM Connections WHERE Owner=$owner", ("$owner", owner));
    }
    private static string Hash(string state) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state)));
    public void SaveOAuth(string state, string protectedPayload, DateTimeOffset expires)
    {
        using var db = Open();
        Execute(db, "DELETE FROM OAuth WHERE Expires < $now", ("$now", DateTimeOffset.UtcNow.ToString("O")));
        Execute(db, "INSERT INTO OAuth VALUES($hash,$payload,$expires)", ("$hash", Hash(state)),
            ("$payload", protectedPayload), ("$expires", expires.ToString("O")));
    }
    public string? ConsumeOAuth(string state)
    {
        if (state.Length > 200) return null;
        using var db = Open();
        using var cmd = Command(db, "DELETE FROM OAuth WHERE Hash=$hash AND Expires >= $now RETURNING Payload",
            ("$hash", Hash(state)), ("$now", DateTimeOffset.UtcNow.ToString("O")));
        return cmd.ExecuteScalar() as string;
    }
    public DriveExportJob Queue(ExportIdentity owner, DriveConnection connection, Guid requestId)
    {
        var job = new DriveExportJob { Owner = owner.Subject, UserId = owner.UserId, RequestId = requestId,
            ConnectionVersion = connection.Version, FolderId = connection.FolderId };
        var local = TimeZoneInfo.ConvertTime(job.CreatedAt, TimeZoneInfo.FindSystemTimeZoneById("Europe/London"));
        job.FileName = $"FTMPersonView_{local:yyyy-MM-dd_HH-mm-ss}_{job.Id:N}.csv";
        using var db = Open();
        Execute(db, "INSERT OR IGNORE INTO Jobs VALUES($id,$owner,$request,$status,$created,$payload)",
            ("$id", job.Id.ToString()), ("$owner", job.Owner), ("$request", requestId.ToString()),
            ("$status", job.Status), ("$created", job.CreatedAt.ToString("O")), ("$payload", JsonSerializer.Serialize(job)));
        var saved = Read<DriveExportJob>(db, "SELECT Payload FROM Jobs WHERE Owner=$owner AND RequestId=$request",
            ("$owner", job.Owner), ("$request", requestId.ToString()))!;
        if (saved.UserId != owner.UserId) throw new ExportException("The export data-owner configuration changed. Start a new export.", 409);
        return saved;
    }
    public DriveExportJob? Job(string owner, Guid id)
    {
        using var db = Open(); return Read<DriveExportJob>(db, "SELECT Payload FROM Jobs WHERE Owner=$owner AND Id=$id",
            ("$owner", owner), ("$id", id.ToString()));
    }
    public DriveExportJob? Latest(string owner)
    {
        using var db = Open(); return Read<DriveExportJob>(db, "SELECT Payload FROM Jobs WHERE Owner=$owner ORDER BY Created DESC LIMIT 1", ("$owner", owner));
    }
    public DriveExportJob? LatestCompleted(string owner)
    {
        using var db = Open(); return Read<DriveExportJob>(db, "SELECT Payload FROM Jobs WHERE Owner=$owner AND Status='completed' ORDER BY Created DESC LIMIT 1", ("$owner", owner));
    }
    public DriveExportJob? Claim()
    {
        using var db = Open();
        using var cmd = Command(db, "UPDATE Jobs SET Status='running' WHERE Id=(SELECT Id FROM Jobs WHERE Status='queued' ORDER BY Created LIMIT 1) AND Status='queued' RETURNING Payload");
        if (cmd.ExecuteScalar() is not string json) return null;
        var job = JsonSerializer.Deserialize<DriveExportJob>(json)!; job.Status = "preparing"; Save(job); return job;
    }
    public void Save(DriveExportJob job)
    {
        using var db = Open(); Execute(db, "UPDATE Jobs SET Status=$status,Payload=$payload WHERE Id=$id AND Owner=$owner",
            ("$status", job.Status is "completed" or "failed" ? job.Status : "running"),
            ("$payload", JsonSerializer.Serialize(job)), ("$id", job.Id.ToString()), ("$owner", job.Owner));
    }
    public void Recover()
    {
        // Saved upload sessions are queried/reconciled by the worker before resending content.
        using var db = Open(); Execute(db, "UPDATE Jobs SET Status='queued' WHERE Status='running'");
    }
    public string CsvPath(Guid id) => Path.Combine(DirectoryPath, id.ToString("N") + ".csv");
}
