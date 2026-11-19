using System.Text;
using ConfigHelper;
using Microsoft.Data.SqlClient;
using Moq;
using MSGSharedData.Data.Imports;
using Xunit;

namespace Mayflower.Tests;

// Opt in to an isolated LocalDB test database; never uses application credentials.
public sealed class CsvLocalDbFactAttribute : FactAttribute
{
    public CsvLocalDbFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("PLACEAPI_TEST_CSV_LOCALDB") != "1")
            Skip = "Set PLACEAPI_TEST_CSV_LOCALDB=1 to test against a disposable SQL Server LocalDB database.";
    }
}

public class PersonCsvImporterTests
{
    private const string Header = "PersonId,Forename,Surname,FatherId,MotherId,BirthYear,BirthLocation,Lat,Long,SubTreeName,CmAmount,Lineage,SegInfo,Source,SubGroup\n";
    private static string Person(int id, string name = "Anne", string tree = "Tree") =>
        $"{id},{name},Smith,15,349,1825,\"Fenstanton, Huntingdonshire\",,,{tree},12.3456,,,,\n";

    [CsvLocalDbFact]
    public async Task PublishesMultipleBatchesAndRollsBackInvalidOrFailedUploads()
    {
        var database = "PlaceApiCsvTest_" + Guid.NewGuid().ToString("N");
        var directory = Path.Combine(Path.GetTempPath(), database);
        Directory.CreateDirectory(directory);
        var masterString = @"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=30";
        await using var master = new SqlConnection(masterString);
        await master.OpenAsync();
        try
        {
            using (var create = master.CreateCommand())
            {
                create.CommandText = $"CREATE DATABASE [{database}] ON (NAME=N'{database}', FILENAME=N'{Path.Combine(directory, "test.mdf").Replace("'", "''")}') LOG ON (NAME=N'{database}_log', FILENAME=N'{Path.Combine(directory, "test.ldf").Replace("'", "''")}');";
                await create.ExecuteNonQueryAsync();
            }
            var connectionString = new SqlConnectionStringBuilder(masterString) { InitialCatalog = database }.ConnectionString;
            await using var verify = new SqlConnection(connectionString);
            await verify.OpenAsync();
            using (var schema = verify.CreateCommand())
            {
                schema.CommandText = """
                    CREATE SCHEMA DNA;
                    """;
                await schema.ExecuteNonQueryAsync();
                schema.CommandText = """
                    CREATE TABLE DNA.TreeImport (
                        Id int PRIMARY KEY, FileName nvarchar(100) NOT NULL, FileSize nvarchar(100),
                        DateImported nvarchar(100), Selected bit NOT NULL, UserId int NOT NULL, PersonsProcessed datetime NULL);
                    CREATE TABLE DNA.FTMPersonView (
                        Id int PRIMARY KEY, ImportId int NOT NULL REFERENCES DNA.TreeImport(Id), UserId int NOT NULL,
                        FirstName nvarchar(500) NOT NULL CHECK (FirstName <> 'RejectPublish'), Surname nvarchar(500),
                        YearStart int, YearEnd int, Location nvarchar(500), Lat decimal(14,10), Lng decimal(14,10),
                        AltLocationDesc nvarchar(500), AltLocation nvarchar(500), AltLat decimal(14,10), AltLong decimal(14,10),
                        Origin nvarchar(250), PersonId int, FatherId int, MotherId int, DirectAncestor bit,
                        LocationsCached bit, RootPerson bit, LinkNode bit, LinkedLocations nvarchar(max),
                        SubTreeName nvarchar(100), Lineage nvarchar(100), SegInfo nvarchar(100), Source nvarchar(100),
                        SubGroup nvarchar(100), CmAmount decimal(12,4));
                    CREATE TABLE DNA.TreeRecord (
                        Id int PRIMARY KEY, Name nvarchar(100) NOT NULL CHECK (Name <> 'RejectTree'),
                        Origin nvarchar(250) NOT NULL, PersonCount int NOT NULL, CM int NOT NULL,
                        Located bit NOT NULL, ImportId int NOT NULL REFERENCES DNA.TreeImport(Id), UserId int NOT NULL);
                    CREATE TABLE DNA.TreeGroups (
                        Id int PRIMARY KEY, GroupName nvarchar(500) NOT NULL,
                        ImportId int NOT NULL REFERENCES DNA.TreeImport(Id), UserId int NOT NULL);
                    CREATE TABLE DNA.TreeRecordMapGroup (
                        Id int PRIMARY KEY, TreeName nvarchar(100) NOT NULL, TreeId int NOT NULL REFERENCES DNA.TreeRecord(Id),
                        GroupName nvarchar(500) NOT NULL, GroupId int NOT NULL REFERENCES DNA.TreeGroups(Id),
                        ImportId int NOT NULL REFERENCES DNA.TreeImport(Id), UserId int NOT NULL);
                    """;
                await schema.ExecuteNonQueryAsync();
            }
            var config = new Mock<IMSGConfigHelper>();
            config.SetupGet(c => c.MSGGenDB01).Returns(connectionString);
            var importer = new PersonCsvImporter(config.Object);
            async Task<PersonCsvImportResult> Upload(string text)
            {
                using var csv = new MemoryStream(Encoding.UTF8.GetBytes(text));
                return await importer.ImportAsync(csv, "people.csv", csv.Length, 7, CancellationToken.None);
            }
            async Task<long> Scalar(string sql)
            {
                using var command = new SqlCommand(sql, verify);
                return Convert.ToInt64(await command.ExecuteScalarAsync());
            }

            var content = Header + string.Concat(Enumerable.Range(1, 2001).Select(id => Person(id)));
            var first = await Upload(content);
            Assert.Equal(2001, first.RowsImported);
            Assert.Equal(2001, await Scalar("SELECT COUNT_BIG(*) FROM DNA.FTMPersonView WHERE UserId=7 AND Origin='Tree' AND SubTreeName IS NULL AND CmAmount=12.3456 AND YearStart=1825 AND YearEnd=1825 AND FatherId=15 AND MotherId=349"));
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecord WHERE ImportId={first.ImportId} AND UserId=7 AND Name='Tree' AND Origin='' AND PersonCount=2001 AND CM=12 AND Located=0"));

            // The same CSV-local IDs are safe in a separate upload. Concurrent allocation must not collide.
            var concurrent = await Task.WhenAll(Upload(Header + Person(1)), Upload(Header + Person(1)));
            Assert.NotEqual(concurrent[0].ImportId, concurrent[1].ImportId);
            Assert.Equal(2003, await Scalar("SELECT COUNT_BIG(DISTINCT Id) FROM DNA.FTMPersonView"));
            Assert.Equal(3, await Scalar("SELECT COUNT_BIG(DISTINCT Id) FROM DNA.TreeRecord"));

            // Both a parser error after a flushed batch and a late SQL failure leave no permanent data.
            await Assert.ThrowsAsync<CsvImportException>(() => Upload(content + Person(3000, tree: new string('x', 101))));
            await Assert.ThrowsAsync<CsvImportException>(() => Upload(Header + Person(1) + Person(1)));
            await Assert.ThrowsAsync<SqlException>(() => Upload(Header + Person(1, "RejectPublish")));
            await Assert.ThrowsAsync<SqlException>(() => Upload(Header + Person(1, tree: "RejectTree")));
            Assert.Equal(3, await Scalar("SELECT COUNT_BIG(*) FROM DNA.TreeImport"));
            Assert.Equal(2003, await Scalar("SELECT COUNT_BIG(*) FROM DNA.FTMPersonView"));
            Assert.Equal(3, await Scalar("SELECT COUNT_BIG(*) FROM DNA.TreeRecord"));
            Assert.Equal(3, await Scalar("SELECT COUNT_BIG(DISTINCT Id) FROM DNA.TreeGroups"));
            Assert.Equal(3, await Scalar("SELECT COUNT_BIG(DISTINCT Id) FROM DNA.TreeRecordMapGroup"));

            var multipleTrees = await Upload(Header + Person(1) + Person(2) + Person(1, tree: "OtherTree"));
            Assert.Equal(2, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecord WHERE ImportId={multipleTrees.ImportId}"));
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecord WHERE ImportId={multipleTrees.ImportId} AND Name='Tree' AND PersonCount=2"));
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecord WHERE ImportId={multipleTrees.ImportId} AND Name='OtherTree' AND PersonCount=1"));
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeGroups WHERE ImportId={multipleTrees.ImportId} AND UserId=7 AND GroupName='people.csv'"));
            Assert.Equal(2, await Scalar($"""
                SELECT COUNT_BIG(*) FROM DNA.TreeRecordMapGroup AS mapping
                JOIN DNA.TreeGroups AS groups ON groups.Id=mapping.GroupId AND groups.ImportId=mapping.ImportId AND groups.UserId=mapping.UserId
                JOIN DNA.TreeRecord AS tree ON tree.Id=mapping.TreeId AND tree.Name=mapping.TreeName AND tree.ImportId=mapping.ImportId AND tree.UserId=mapping.UserId
                WHERE mapping.ImportId={multipleTrees.ImportId} AND mapping.UserId=7 AND mapping.GroupName='people.csv' AND groups.GroupName=mapping.GroupName
                """));
        }
        finally
        {
            SqlConnection.ClearAllPools();
            using var drop = master.CreateCommand();
            drop.CommandText = $"IF DB_ID(N'{database}') IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END";
            await drop.ExecuteNonQueryAsync();
            if (!Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory);
        }
    }
}
