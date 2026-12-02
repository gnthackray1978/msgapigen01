using ConfigHelper;
using FTMContextNet.Data;
using LoggingLib;
using Mayflower.Core.Domain.Entities.NonPersistent.Places;
using Microsoft.Data.SqlClient;

namespace Mayflower.Tests;

public sealed class CoordinateLocalDbFactAttribute : FactAttribute
{
    public CoordinateLocalDbFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("MSGAPI_TEST_COORDINATES_LOCALDB") != "1")
            Skip = "Set MSGAPI_TEST_COORDINATES_LOCALDB=1 to test against a disposable SQL Server LocalDB database.";
    }
}

public class CoordinateUpdateSqlTests
{
    [CoordinateLocalDbFact]
    public async Task ScopedWrites_IgnoreOutOfScopeIdsAndIsolateConcurrentStaging()
    {
        // Uses only a new disposable database, never application credentials or tables.
        var database = "MSGAPICoordinates_" + Guid.NewGuid().ToString("N");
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
                schema.CommandText = "CREATE SCHEMA DNA;";
                await schema.ExecuteNonQueryAsync();
                schema.CommandText = """
                    CREATE TABLE DNA.FTMPersonView (
                        Id int PRIMARY KEY, ImportId int NOT NULL, UserId int NOT NULL,
                        Lat decimal(14,10) NOT NULL, Lng decimal(14,10) NOT NULL,
                        AltLat decimal(14,10) NOT NULL, AltLong decimal(14,10) NOT NULL,
                        LocationsCached bit NOT NULL);
                    INSERT INTO DNA.FTMPersonView VALUES
                        (101,10,7,0,0,0,0,0), (102,11,7,0,0,0,0,0),
                        (103,20,8,0,0,0,0,0), (104,10,8,0,0,0,0,0), (105,20,7,0,0,0,0,0),
                        (106,10,7,0,0,51,1,1), (107,10,7,52,-1,51,1,0),
                        (108,10,7,0,0,51,1,0), (109,10,7,52,-1,0,0,0), (110,10,7,0,12,0,0,0);
                    """;
                await schema.ExecuteNonQueryAsync();
            }
            void Apply(int importId, int userId, string latitude)
            {
                var config = new Mock<IMSGConfigHelper>();
                config.SetupGet(c => c.MSGGenDB01).Returns(connectionString);
                using var context = new AzurePersistedCacheContext(Mock.Of<IAzureDBHelpers>(), config.Object, Mock.Of<Ilog>());
                // Deliberately include every ID: persistence must enforce both scope fields itself.
                context.BulkUpdatePersonLocations(Enumerable.Range(101, 10).Select(id => new PlaceLocationDto
                {
                    Id = id, BirthLat = latitude, BirthLong = "-0.4", AltLat = "51.5", AltLong = "0.1",
                    UpdateBirthCoordinates = true, UpdateAltCoordinates = true
                }).ToList(), importId, userId);
            }

            // No dbo.__TempLocationUpdate table is created or required.
            Apply(10, 7, "52.8");
            await AssertRows(52.8m, 0m);
            Apply(20, 99, "66"); // Even a valid import ID cannot authorize another user.
            await AssertRows(52.8m, 0m);

            using (var reset = verify.CreateCommand())
            {
                reset.CommandText = "UPDATE DNA.FTMPersonView SET Lat=0, Lng=0, AltLat=0, AltLong=0, LocationsCached=0 WHERE Id=101;";
                await reset.ExecuteNonQueryAsync();
            }
            await Task.WhenAll(Task.Run(() => Apply(10, 7, "53.1")), Task.Run(() => Apply(20, 8, "54.2")));
            await AssertRows(53.1m, 54.2m);
            // Repeating an update must not replace coordinates filled by an earlier operation.
            Apply(10, 7, "66");
            Apply(20, 8, "66");
            await AssertRows(53.1m, 54.2m);

            async Task AssertRows(decimal ownLatitude, decimal otherLatitude)
            {
                using var query = verify.CreateCommand();
                query.CommandText = "SELECT Id, Lat, Lng, AltLat, AltLong, LocationsCached FROM DNA.FTMPersonView ORDER BY Id;";
                await using var rows = await query.ExecuteReaderAsync();
                var count = 0;
                while (await rows.ReadAsync())
                {
                    count++;
                    var id = rows.GetInt32(0);
                    var expectedLatitude = id == 101 ? ownLatitude : id == 103 ? otherLatitude : 0m;
                    var updated = expectedLatitude != 0m;
                    var expected = id switch
                    {
                        106 => (0m, 0m, 51m, 1m, true), // Explicit CSV zero coordinates are protected.
                        107 => (52m, -1m, 51m, 1m, false), // Existing legacy coordinates, flag unset.
                        108 => (52.8m, -0.4m, 51m, 1m, true), // Fill primary, preserve alternate.
                        109 => (52m, -1m, 51.5m, 0.1m, false), // Preserve primary, fill alternate.
                        110 => (0m, 12m, 51.5m, 0.1m, false), // A single zero is not a missing pair.
                        _ => (expectedLatitude, updated ? -0.4m : 0m, updated ? 51.5m : 0m, updated ? 0.1m : 0m, updated)
                    };
                    Assert.Equal(expected.Item1, rows.GetDecimal(1));
                    Assert.Equal(expected.Item2, rows.GetDecimal(2));
                    Assert.Equal(expected.Item3, rows.GetDecimal(3));
                    Assert.Equal(expected.Item4, rows.GetDecimal(4));
                    Assert.Equal(expected.Item5, rows.GetBoolean(5));
                }
                Assert.Equal(10, count);
            }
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
