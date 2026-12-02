using Api.DriveExports;
using ConfigHelper;
using Microsoft.Data.SqlClient;

namespace Mayflower.Tests;

public sealed class DriveExportLocalDbFactAttribute : FactAttribute
{
    public DriveExportLocalDbFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("MSGAPI_TEST_DRIVE_LOCALDB") != "1")
            Skip = "Set MSGAPI_TEST_DRIVE_LOCALDB=1 to run against a disposable LocalDB database.";
    }
}

public class DriveExportSqlTests
{
    [DriveExportLocalDbFact]
    public async Task SqlSnapshot_IncludesAllOwnedImportsWithoutAnalysisFilters()
    {
        var database = "MSGAPIDriveExport_" + Guid.NewGuid().ToString("N");
        var directory = Path.Combine(Path.GetTempPath(), database);
        Directory.CreateDirectory(directory);
        var masterString = @"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=30";
        await using var master = new SqlConnection(masterString); await master.OpenAsync();
        try
        {
            using (var create = master.CreateCommand())
            {
                create.CommandText = $"CREATE DATABASE [{database}] ON (NAME=N'{database}', FILENAME=N'{Path.Combine(directory, "test.mdf").Replace("'", "''")}') LOG ON (NAME=N'{database}_log', FILENAME=N'{Path.Combine(directory, "test.ldf").Replace("'", "''")}');";
                await create.ExecuteNonQueryAsync();
            }
            var connectionString = new SqlConnectionStringBuilder(masterString) { InitialCatalog = database }.ConnectionString;
            await using var seed = new SqlConnection(connectionString); await seed.OpenAsync();
            using (var schema = seed.CreateCommand())
            {
                schema.CommandText = "CREATE SCHEMA DNA;"; await schema.ExecuteNonQueryAsync();
                var integers = new[] { "Id", "PersonId", "ImportId", "UserId", "YearStart", "YearEnd", "FatherId", "MotherId" };
                var decimals = new[] { "Lat", "Lng", "AltLat", "AltLong", "CmAmount" };
                var bits = new[] { "LocationsCached", "DirectAncestor", "RootPerson", "LinkNode" };
                schema.CommandText = "CREATE TABLE DNA.FTMPersonView (" + string.Join(",", PersonSnapshot.Columns.Select(column =>
                    $"[{column}] " + (integers.Contains(column) ? "int" : decimals.Contains(column) ? "decimal(18,4)" : bits.Contains(column) ? "bit" : "nvarchar(max)"))) + ");"
                    + "INSERT INTO DNA.FTMPersonView (Id,PersonId,UserId,ImportId,FirstName,Surname,Origin,YearStart,FatherId) VALUES"
                    + "(1,101,7,10,'unknown','Smith','pat tree',0,15),"
                    + "(2,102,7,11,'Anne','Jones','other tree',1850,101),"
                    + "(3,103,8,12,'Other','Owner','private tree',1800,0);";
                await schema.ExecuteNonQueryAsync();
            }
            var config = new Mock<IMSGConfigHelper>(); config.Setup(c => c.MSGGenDB01).Returns(connectionString);
            var source = new SqlPersonSnapshotSource(config.Object);
            var rows = new List<object?[]>();
            await foreach (var row in source.Rows(7, CancellationToken.None)) rows.Add(row);
            Assert.Equal(2, rows.Count);
            Assert.Equal(new object[] { 1, 2 }, rows.Select(r => r[0]).ToArray());
            Assert.Equal(new object[] { 10, 11 }, rows.Select(r => r[Array.IndexOf(PersonSnapshot.Columns, "ImportId")]).ToArray());
            Assert.Equal("unknown", rows[0][Array.IndexOf(PersonSnapshot.Columns, "FirstName")]);
            Assert.Equal("Smith", rows[0][Array.IndexOf(PersonSnapshot.Columns, "Surname")]);
            Assert.Equal("Jones", rows[1][Array.IndexOf(PersonSnapshot.Columns, "Surname")]);
            Assert.Equal(15, rows[0][Array.IndexOf(PersonSnapshot.Columns, "FatherId")]);
            var previewSource = new SqlDuplicatePreviewSource(config.Object);
            var previewPeople = await previewSource.Find(7, new[] { 1, 3 }, CancellationToken.None);
            var owned = Assert.Single(previewPeople);
            Assert.Equal(1, owned.Id); // Database row Id, not imported PersonId 101.
            Assert.Equal(10, owned.ImportId);
            Assert.Equal("Smith", owned.Surname);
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
