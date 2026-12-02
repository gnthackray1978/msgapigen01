using System.Data;
using Api.DriveExports;
using ConfigHelper;
using Microsoft.Data.SqlClient;

namespace Mayflower.Tests;

public class DuplicateImportSqlTests
{
    [DriveExportLocalDbFact]
    public async Task Replacement_HandlesLargeReportsRetainsOtherUsersAndSupportsRetryAndConcurrentOwners()
    {
        await using var database = await Database.Create();
        var people = Enumerable.Range(1, 3000).Select(i => Person(i, i % 2 == 1 ? $"A-{i / 2}" : $"B-{(i - 1) / 2}")).ToArray();
        await database.Seed(7, people);
        var otherPeople = new[] { Person(4001, "Other A"), Person(4002, "Other B") };
        await database.Seed(8, otherPeople);
        await database.Sql("INSERT INTO DNA.DupeEntries (ID,PersonID,Ident,Origin,YearStart,YearEnd,Location,FirstName,Surname,ImportId,UserId,MatchType) VALUES"
            + "(1,500,'old-own','Old tree',1800,1800,'Old place','Old','Own',10,7,0),"
            + "(9000,600,'other-owner','Private tree',1700,1700,'Private place','Private','Owner',20,8,2);");
        var ownBefore = await database.Store.State(7, default);
        var otherBefore = await database.Store.State(8, default);
        var members = people.Select((p, i) => new DuplicateCsvRow("match-" + i / 2, p.Id)).ToArray();
        var result = await database.Store.Replace(7, members, DuplicateFingerprints.People(people), ownBefore.Hash, () => { }, default);
        Assert.Equal(1, result.PreviousEntries); Assert.Equal(3000, result.ImportedEntries); Assert.Equal(1500, result.Groups);
        Assert.Equal(otherBefore, await database.Store.State(8, default));
        Assert.Equal(3000, await database.Scalar("SELECT COUNT(*) FROM DNA.DupeEntries WHERE UserId=7 AND PersonID BETWEEN 1 AND 3000"));
        Assert.Equal(0, await database.Scalar("SELECT COUNT(*) FROM DNA.DupeEntries WHERE UserId=7 AND PersonID>=10000"));
        Assert.Equal(1, await database.Scalar("SELECT COUNT(*) FROM DNA.DupeEntries WHERE UserId=8 AND ID=9000"));
        var after = await database.Store.State(7, default);
        var retry = await database.Store.Replace(7, members, DuplicateFingerprints.People(people), ownBefore.Hash, () => { }, default);
        Assert.True(retry.AlreadyApplied); Assert.Equal(after, await database.Store.State(7, default));

        var smallPeople = people.Take(2).ToArray();
        await Task.WhenAll(
            database.Store.Replace(7, smallPeople.Select(p => new DuplicateCsvRow("own", p.Id)).ToArray(),
                DuplicateFingerprints.People(smallPeople), after.Hash, () => { }, default),
            database.Store.Replace(8, otherPeople.Select(p => new DuplicateCsvRow("other", p.Id)).ToArray(),
                DuplicateFingerprints.People(otherPeople), otherBefore.Hash, () => { }, default));
        Assert.Equal(4, await database.Scalar("SELECT COUNT(*) FROM DNA.DupeEntries"));
        Assert.Equal(4, await database.Scalar("SELECT COUNT(DISTINCT ID) FROM DNA.DupeEntries"));
        Assert.Equal(2, (await database.Store.State(7, default)).Entries);
        Assert.Equal(2, (await database.Store.State(8, default)).Entries);
    }

    [DriveExportLocalDbFact]
    public async Task Replacement_RollsBackInsertFailureAndConnectionChangeRejectsStaleDataAndAllowsExplicitEmptyResult()
    {
        await using var database = await Database.Create();
        var people = new[] { Person(1, "Tree A"), Person(2, "Tree B") };
        await database.Seed(7, people);
        await database.Sql("INSERT INTO DNA.DupeEntries (ID,PersonID,Ident,Origin,YearStart,YearEnd,Location,FirstName,Surname,ImportId,UserId,MatchType) VALUES"
            + "(1,500,'old-own','Old tree',1800,1800,'Old place','Old','Own',10,7,0),"
            + "(99,600,'other-owner','Private tree',1700,1700,'Private place','Private','Owner',20,8,2);");
        var before = await database.Store.State(7, default);
        var other = await database.Store.State(8, default);
        var members = people.Select(p => new DuplicateCsvRow("match", p.Id)).ToArray();
        var peopleHash = DuplicateFingerprints.People(people);
        await database.Sql("CREATE TRIGGER DNA.RejectDuplicateImport ON DNA.DupeEntries AFTER INSERT AS BEGIN IF EXISTS (SELECT 1 FROM inserted WHERE UserId=7) THROW 51000, 'Simulated insert failure', 1; END;");
        await Assert.ThrowsAsync<SqlException>(() => database.Store.Replace(7, members, peopleHash, before.Hash, () => { }, default));
        Assert.Equal(before, await database.Store.State(7, default));
        Assert.Equal(other, await database.Store.State(8, default));
        await database.Sql("DROP TRIGGER DNA.RejectDuplicateImport;");
        await database.Sql("CREATE TRIGGER DNA.AlterDuplicateImport ON DNA.DupeEntries AFTER INSERT AS BEGIN UPDATE d SET MatchType=NULL FROM DNA.DupeEntries d JOIN inserted i ON d.ID=i.ID WHERE d.UserId=7; END;");
        await Assert.ThrowsAsync<ExportException>(() => database.Store.Replace(7, members, peopleHash, before.Hash, () => { }, default));
        Assert.Equal(before, await database.Store.State(7, default));
        await database.Sql("DROP TRIGGER DNA.AlterDuplicateImport;");
        var checks = 0;
        await Assert.ThrowsAsync<ExportException>(() => database.Store.Replace(7, members, peopleHash, before.Hash,
            () => { if (++checks == 2) throw new ExportException("Connection changed", 409); }, default));
        Assert.Equal(before, await database.Store.State(7, default));
        await database.Sql("UPDATE DNA.FTMPersonView SET YearStart=1851 WHERE Id=1;");
        var changedPerson = await Assert.ThrowsAsync<ExportException>(() => database.Store.Replace(7, members, peopleHash, before.Hash, () => { }, default));
        Assert.Equal(409, changedPerson.StatusCode);
        Assert.Equal(before, await database.Store.State(7, default));
        await database.Sql("UPDATE DNA.FTMPersonView SET YearStart=1850 WHERE Id=1;");
        await database.Sql("UPDATE DNA.DupeEntries SET Location='Changed' WHERE UserId=7;");
        var changedList = await Assert.ThrowsAsync<ExportException>(() => database.Store.Replace(7, members, peopleHash, before.Hash, () => { }, default));
        Assert.Equal(409, changedList.StatusCode);
        var latest = await database.Store.State(7, default);
        var cleared = await database.Store.Replace(7, Array.Empty<DuplicateCsvRow>(),
            DuplicateFingerprints.People(Array.Empty<DuplicatePreviewPerson>()), latest.Hash, () => { }, default);
        Assert.Equal(0, cleared.ImportedEntries);
        Assert.Equal(0, (await database.Store.State(7, default)).Entries);
        Assert.Equal(other, await database.Store.State(8, default));
    }

    private static DuplicatePreviewPerson Person(int id, string origin) => new(id, 10, origin, "Anne", "Example", 1850, 1850, "Lincoln/Lincolnshire/England");

    private sealed class Database : IAsyncDisposable
    {
        public SqlDuplicateListStore Store { get; }
        private readonly SqlConnection _master;
        private readonly string _name, _directory, _connectionString;
        private Database(SqlConnection master, string name, string directory, string connectionString)
        {
            _master = master; _name = name; _directory = directory; _connectionString = connectionString;
            var config = new Mock<IMSGConfigHelper>(); config.Setup(c => c.MSGGenDB01).Returns(connectionString);
            Store = new SqlDuplicateListStore(config.Object);
        }
        public static async Task<Database> Create()
        {
            var name = "MSGAPIDuplicateImport_" + Guid.NewGuid().ToString("N");
            var directory = Path.Combine(Path.GetTempPath(), name); Directory.CreateDirectory(directory);
            var master = new SqlConnection(@"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=30");
            await master.OpenAsync();
            using var command = master.CreateCommand();
            command.CommandText = $"CREATE DATABASE [{name}] ON (NAME=N'{name}', FILENAME=N'{Path.Combine(directory, "test.mdf").Replace("'", "''")}') LOG ON (NAME=N'{name}_log', FILENAME=N'{Path.Combine(directory, "test.ldf").Replace("'", "''")}');";
            await command.ExecuteNonQueryAsync();
            var result = new Database(master, name, directory, new SqlConnectionStringBuilder(master.ConnectionString) { InitialCatalog = name }.ConnectionString);
            try
            {
                await result.Sql("CREATE SCHEMA DNA;");
                await result.Sql("CREATE TABLE DNA.FTMPersonView (Id int PRIMARY KEY, PersonId int, UserId int, ImportId int, Origin varchar(500), FirstName varchar(500), Surname varchar(500), YearStart int, YearEnd int, Location varchar(max));"
                    + "CREATE TABLE DNA.DupeEntries (ID int PRIMARY KEY, PersonID int, Ident varchar(max), Origin varchar(500), YearStart int NOT NULL, YearEnd int NOT NULL, Location varchar(max), FirstName varchar(500), Surname varchar(500), ImportId int, UserId int, MatchType int);");
                return result;
            }
            catch { await result.DisposeAsync(); throw; }
        }
        public async Task Seed(int userId, IReadOnlyList<DuplicatePreviewPerson> people)
        {
            using var rows = new DataTable();
            foreach (var column in new[] { "Id", "PersonId", "UserId", "ImportId", "Origin", "FirstName", "Surname", "YearStart", "YearEnd", "Location" })
                rows.Columns.Add(column, column is "Id" or "PersonId" or "UserId" or "ImportId" or "YearStart" or "YearEnd" ? typeof(int) : typeof(string));
            foreach (var p in people) rows.Rows.Add(p.Id, p.Id + 10000, userId, p.ImportId, p.Origin, p.FirstName, p.Surname, p.YearStart, p.YearEnd, p.Location);
            await using var connection = new SqlConnection(_connectionString); await connection.OpenAsync();
            using var bulk = new SqlBulkCopy(connection) { DestinationTableName = "DNA.FTMPersonView" };
            foreach (DataColumn column in rows.Columns) bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
            await bulk.WriteToServerAsync(rows);
        }
        public async Task Sql(string sql)
        {
            await using var connection = new SqlConnection(_connectionString); await connection.OpenAsync();
            using var command = connection.CreateCommand(); command.CommandText = sql; await command.ExecuteNonQueryAsync();
        }
        public async Task<int> Scalar(string sql)
        {
            await using var connection = new SqlConnection(_connectionString); await connection.OpenAsync();
            using var command = connection.CreateCommand(); command.CommandText = sql; return Convert.ToInt32(await command.ExecuteScalarAsync());
        }
        public async ValueTask DisposeAsync()
        {
            SqlConnection.ClearAllPools();
            using var command = _master.CreateCommand();
            command.CommandText = $"IF DB_ID(N'{_name}') IS NOT NULL BEGIN ALTER DATABASE [{_name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_name}]; END";
            await command.ExecuteNonQueryAsync(); await _master.DisposeAsync();
            if (!Directory.EnumerateFileSystemEntries(_directory).Any()) Directory.Delete(_directory);
        }
    }
}
