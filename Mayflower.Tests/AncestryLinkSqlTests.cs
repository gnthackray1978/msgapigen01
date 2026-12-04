using System.Runtime.CompilerServices;
using Api.AncestryLinks;
using Api.DriveExports;
using ConfigHelper;
using Microsoft.Data.SqlClient;

namespace Mayflower.Tests;

public class AncestryLinkSqlTests
{
    private static string Migration([CallerFilePath] string source = "") => File.ReadAllText(Path.Combine(
        Path.GetDirectoryName(source)!, "..", "Mayflower.Core", "Data", "Sql", "20261204_AddTreeRecordAncestryLink.sql"));
    private static string ActiveMigration([CallerFilePath] string source = "") => File.ReadAllText(Path.Combine(
        Path.GetDirectoryName(source)!, "..", "Mayflower.Core", "Data", "Sql", "20261204_AddTreeRecordIsActive.sql"));

    [DriveExportLocalDbFact]
    public async Task OwnedLinks_ValidatePreviewRetryAndRollbackWithoutOverwritingOtherOwners()
    {
        var database = "MSGAPIAncestryLinks_" + Guid.NewGuid().ToString("N");
        var directory = Path.Combine(Path.GetTempPath(), database); Directory.CreateDirectory(directory);
        var masterString = @"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=30";
        await using var master = new SqlConnection(masterString); await master.OpenAsync();
        try
        {
            using (var create = master.CreateCommand())
            {
                create.CommandText = $"CREATE DATABASE [{database}] ON (NAME=N'{database}', FILENAME=N'{Path.Combine(directory, "test.mdf").Replace("'", "''")}') LOG ON (NAME=N'{database}_log', FILENAME=N'{Path.Combine(directory, "test.ldf").Replace("'", "''")}');";
                await create.ExecuteNonQueryAsync();
            }
            var cs = new SqlConnectionStringBuilder(masterString) { InitialCatalog = database }.ConnectionString;
            await using var connection = new SqlConnection(cs); await connection.OpenAsync();
            async Task Execute(string sql) { using var cmd = connection.CreateCommand(); cmd.CommandText = sql; await cmd.ExecuteNonQueryAsync(); }
            await Execute("CREATE SCHEMA DNA;");
            await Execute("CREATE TABLE DNA.TreeImport (Id int PRIMARY KEY,FileName nvarchar(100),UserId int); CREATE TABLE DNA.TreeRecord (Id int PRIMARY KEY,Name nvarchar(100),ImportId int,UserId int); INSERT INTO DNA.TreeImport VALUES (10,'mine.csv',7),(20,'other.csv',8); INSERT INTO DNA.TreeRecord VALUES (1,'Alpha',10,7),(2,'Beta',10,7),(3,'Private',20,8);");
            await Execute(Migration()); await Execute(Migration()); // Additive and repeatable.
            await Execute(ActiveMigration()); await Execute(ActiveMigration()); // Existing rows become active.
            var config = new Mock<IMSGConfigHelper>(); config.Setup(c => c.MSGGenDB01).Returns(cs);
            var store = new SqlAncestryLinkStore(config.Object);
            var import = Assert.Single(await store.Imports(7, default)); Assert.Equal(10, import.Id); Assert.Equal(2, import.TreeCount);
            await Assert.ThrowsAsync<ExportException>(() => store.Trees(7, 20, default));
            var trees = await store.Trees(7, 10, default);
            Assert.Equal(2, trees.Count);
            var links = new[] { new ReadyAncestryLink(1, "Alpha", "https://www.ancestry.co.uk/family-tree/tree/123/family?cfpid=11"),
                                new ReadyAncestryLink(2, "Beta", "https://www.ancestry.co.uk/family-tree/tree/123/family?cfpid=22") };
            var result = await store.Apply(7, 10, AncestryLinkService.Fingerprint(trees), links, default);
            Assert.Equal(2, result.Updated); Assert.Empty(await store.Links(8, default));
            Assert.Equal(2, (await store.Links(7, default)).Count);
            var retry = await store.Apply(7, 10, AncestryLinkService.Fingerprint(trees), links, default);
            Assert.Equal(0, retry.Updated); Assert.Equal(2, retry.Unchanged);
            await Assert.ThrowsAsync<ExportException>(() => store.Apply(8, 10, AncestryLinkService.Fingerprint(trees), links, default));
            await Execute("UPDATE DNA.TreeRecord SET AncestryLink=NULL WHERE UserId=7;");
            trees = await store.Trees(7, 10, default);
            await Execute("UPDATE DNA.TreeRecord SET Name='Renamed' WHERE Id=1;");
            await Assert.ThrowsAsync<ExportException>(() => store.Apply(7, 10, AncestryLinkService.Fingerprint(trees), links, default));
            Assert.Empty(await store.Links(7, default));
            await Execute("UPDATE DNA.TreeRecord SET Name='Alpha' WHERE Id=1;");
            trees = await store.Trees(7, 10, default);
            await Execute("CREATE TRIGGER RejectBeta ON DNA.TreeRecord AFTER UPDATE AS IF EXISTS(SELECT 1 FROM inserted WHERE Id=2 AND AncestryLink IS NOT NULL) THROW 51000,'test failure',1;");
            await Assert.ThrowsAsync<SqlException>(() => store.Apply(7, 10, AncestryLinkService.Fingerprint(trees), links, default));
            Assert.Empty(await store.Links(7, default)); // First write rolled back too.
        }
        finally
        {
            SqlConnection.ClearAllPools(); using var drop = master.CreateCommand();
            drop.CommandText = $"IF DB_ID(N'{database}') IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END";
            await drop.ExecuteNonQueryAsync();
            if (!Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory);
        }
    }
}
