using System.Text;
using System.Runtime.CompilerServices;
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
    private static string ActiveMigration([CallerFilePath] string source = "") => File.ReadAllText(Path.Combine(
        Path.GetDirectoryName(source)!, "..", "Mayflower.Core", "Data", "Sql", "20261204_AddTreeRecordIsActive.sql"));
    private const string Header = "PersonId,Forename,Surname,FatherId,MotherId,BirthYear,BirthLocation,Lat,Long,SubTreeName,CmAmount,Lineage,SegInfo,Source,SubGroup\n";
    private static string Person(int id, string name = "Anne", string tree = "Tree", int fatherId = 15, int motherId = 349) =>
        $"{id},{name},Smith,{fatherId},{motherId},1825,\"Fenstanton, Huntingdonshire\",,,{tree},12.3456,,,,\n";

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
                        DateImported nvarchar(100), Selected bit NOT NULL, UserId int NOT NULL, PersonsProcessed datetime NULL,
                        DupesProcessed datetime NULL, MissingLocationsProcessed datetime NULL, GeocodingProcessed datetime NULL, CCProcessed datetime NULL);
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
                        Located bit NOT NULL, ImportId int NOT NULL REFERENCES DNA.TreeImport(Id), UserId int NOT NULL, AncestryLink nvarchar(500) NULL);
                    CREATE TABLE DNA.TreeGroups (
                        Id int PRIMARY KEY, GroupName nvarchar(500) NOT NULL,
                        ImportId int NOT NULL REFERENCES DNA.TreeImport(Id), UserId int NOT NULL);
                    CREATE TABLE DNA.TreeRecordMapGroup (
                        Id int PRIMARY KEY, TreeName nvarchar(100) NOT NULL, TreeId int NOT NULL REFERENCES DNA.TreeRecord(Id),
                        GroupName nvarchar(500) NOT NULL, GroupId int NOT NULL REFERENCES DNA.TreeGroups(Id),
                        ImportId int NOT NULL REFERENCES DNA.TreeImport(Id), UserId int NOT NULL);
                    CREATE TABLE DNA.DupeEntries (ID int PRIMARY KEY,PersonID int,Ident varchar(max),ImportId int,UserId int);
                    CREATE TABLE DNA.Relationships (Id int PRIMARY KEY,ImportId int,UserId int);
                    CREATE TABLE DNA.PersonOrigins (Id int PRIMARY KEY,ImportId int,UserId int);
                    """;
                await schema.ExecuteNonQueryAsync();
                schema.CommandText = ActiveMigration();
                await schema.ExecuteNonQueryAsync();
                await schema.ExecuteNonQueryAsync();
                schema.CommandText = TreeWorkspaceTests.Migration();
                await schema.ExecuteNonQueryAsync();
                schema.CommandText = TreeWorkspaceTests.NotesMigration();
                await schema.ExecuteNonQueryAsync();
            }
            var config = new Mock<IMSGConfigHelper>();
            config.SetupGet(c => c.MSGGenDB01).Returns(connectionString);
            var importer = new PersonCsvImporter(config.Object);
            async Task<PersonCsvImportResult> Upload(string text, string fileName = "people.csv", int userId = 7, int? replaceImportId = null)
            {
                using var csv = new MemoryStream(Encoding.UTF8.GetBytes(text));
                return await importer.ImportAsync(csv, fileName, csv.Length, userId, CancellationToken.None, replaceImportId);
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
            Assert.Equal(2003, await Scalar("SELECT COUNT_BIG(DISTINCT PersonId) FROM DNA.FTMPersonView WHERE PersonId=Id"));
            Assert.Equal(2, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.FTMPersonView WHERE ImportId IN ({concurrent[0].ImportId},{concurrent[1].ImportId}) AND FatherId=0 AND MotherId=0"));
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

            // Repeated local IDs in different trees must resolve to their own parents, including forward references.
            var family = await Upload(Header
                + Person(900, "ChildA", "FamilyA", 100, 200)
                + Person(900, "ChildB", "FamilyB", 100, 200)
                + Person(100, "FatherA", "FamilyA", 0, 0)
                + Person(200, "MotherA", "FamilyA", 0, 0)
                + Person(100, "FatherB", "FamilyB", 0, 0));
            Assert.Equal(5, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.FTMPersonView WHERE ImportId={family.ImportId} AND PersonId=Id"));
            Assert.Equal(1, await Scalar($"""
                SELECT COUNT_BIG(*) FROM DNA.FTMPersonView AS child
                JOIN DNA.FTMPersonView AS father ON father.Id=child.FatherId AND father.ImportId=child.ImportId AND father.Origin=child.Origin
                JOIN DNA.FTMPersonView AS mother ON mother.Id=child.MotherId AND mother.ImportId=child.ImportId AND mother.Origin=child.Origin
                WHERE child.ImportId={family.ImportId} AND child.FirstName='ChildA' AND father.FirstName='FatherA' AND mother.FirstName='MotherA'
                """));
            Assert.Equal(1, await Scalar($"""
                SELECT COUNT_BIG(*) FROM DNA.FTMPersonView AS child
                JOIN DNA.FTMPersonView AS father ON father.Id=child.FatherId AND father.ImportId=child.ImportId AND father.Origin=child.Origin
                WHERE child.ImportId={family.ImportId} AND child.FirstName='ChildB' AND father.FirstName='FatherB' AND child.MotherId=0
                """));
            Assert.Equal(3, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.FTMPersonView WHERE ImportId={family.ImportId} AND FatherId=0 AND MotherId=0"));
            // A repeat of the same source file retains a unique, exact-name link.
            using (var link = verify.CreateCommand())
            {
                link.CommandText = $"UPDATE DNA.TreeRecord SET AncestryLink='https://www.ancestry.co.uk/family-tree/tree/123/family?cfpid=456' WHERE ImportId={family.ImportId} AND Name='FamilyA';";
                await link.ExecuteNonQueryAsync();
            }
            var repeat = await Upload(Header + Person(1, tree: "FamilyA", fatherId: 0, motherId: 0));
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecord WHERE ImportId={repeat.ImportId} AND AncestryLink='https://www.ancestry.co.uk/family-tree/tree/123/family?cfpid=456'"));

            // A same-name tree in another source file or another owner's upload must not inherit it.
            var differentFile = await Upload(Header + Person(1, tree: "FamilyA"), fileName: "other.csv");
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecord WHERE ImportId={differentFile.ImportId} AND UserId=7 AND Name='FamilyA' AND AncestryLink IS NULL"));
            var differentOwner = await Upload(Header + Person(1, tree: "FamilyA"), userId: 8);
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecord WHERE ImportId={differentOwner.ImportId} AND UserId=8 AND Name='FamilyA' AND AncestryLink IS NULL"));

            // Two disagreeing links in the same owner/file/name scope require a new explicit choice.
            using (var link = verify.CreateCommand())
            {
                link.CommandText = $"UPDATE DNA.TreeRecord SET AncestryLink='https://www.ancestry.co.uk/family-tree/tree/789/family?cfpid=987' WHERE ImportId={repeat.ImportId} AND Name='FamilyA';";
                await link.ExecuteNonQueryAsync();
            }
            Assert.Equal(2, await Scalar($"SELECT COUNT_BIG(DISTINCT AncestryLink) FROM DNA.TreeRecord WHERE ImportId IN ({family.ImportId},{repeat.ImportId}) AND Name='FamilyA'"));
            var conflictingHistory = await Upload(Header + Person(1, tree: "FamilyA"));
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecord WHERE ImportId={conflictingHistory.ImportId} AND UserId=7 AND Name='FamilyA' AND AncestryLink IS NULL"));

            // Updating a chosen CSV replaces its people, preserves tree IDs/metadata, and inactivates missing trees.
            var updating = await Upload(Header + Person(1, tree: "Keep") + Person(2, tree: "Missing"), fileName: "original.csv");
            var keepId = await Scalar($"SELECT Id FROM DNA.TreeRecord WHERE ImportId={updating.ImportId} AND Name='Keep'");
            var missingId = await Scalar($"SELECT Id FROM DNA.TreeRecord WHERE ImportId={updating.ImportId} AND Name='Missing'");
            var oldMaxPerson = await Scalar("SELECT MAX(Id) FROM DNA.FTMPersonView");
            var otherPeople = await Scalar($"SELECT COUNT_BIG(*) FROM DNA.FTMPersonView WHERE ImportId<>{updating.ImportId}");
            var importsBefore = await Scalar("SELECT COUNT_BIG(*) FROM DNA.TreeImport");
            async Task Execute(string sql) { using var command = new SqlCommand(sql, verify); await command.ExecuteNonQueryAsync(); }
            await Execute($"""
                UPDATE DNA.TreeRecord SET AncestryLink='https://www.ancestry.co.uk/family-tree/tree/123/family?cfpid=456',Located=1,Origin='Lincolnshire' WHERE ImportId={updating.ImportId};
                UPDATE DNA.TreeImport SET Selected=1,DupesProcessed=GETDATE(),MissingLocationsProcessed=GETDATE(),GeocodingProcessed=GETDATE(),CCProcessed=GETDATE() WHERE Id={updating.ImportId};
                INSERT INTO DNA.TreeGroups VALUES (100000,'Interested in these',{updating.ImportId},7);
                INSERT INTO DNA.TreeRecordMapGroup VALUES (100000,'Keep',{keepId},'Interested in these',100000,{updating.ImportId},7),
                    (100001,'Missing',{missingId},'Interested in these',100000,{updating.ImportId},7);
                INSERT INTO DNA.DupeEntries VALUES (1,{oldMaxPerson},'affected',{updating.ImportId},7),(2,1,'affected',{first.ImportId},7),
                    (3,1,'unaffected',{first.ImportId},7),(4,1,'affected',{differentOwner.ImportId},8);
                INSERT INTO DNA.Relationships VALUES (1,{updating.ImportId},7),(2,{first.ImportId},7),(3,{differentOwner.ImportId},8);
                INSERT INTO DNA.PersonOrigins VALUES (1,{updating.ImportId},7),(2,{first.ImportId},7),(3,{differentOwner.ImportId},8);
                """);
            var workspace = new Api.TreeWorkspace.SqlTreeWorkspace(config.Object);
            await workspace.SaveNotes(7,(int)keepId,"Keep this research\nAcross CSV updates",default);
            await workspace.SaveNotes(7,(int)missingId,"Retain while inactive",default);
            var research = await workspace.SaveGroup(7,null,"Stable research","#123456",default);
            await workspace.SetMembership(7,(int)keepId,research.Id,true,default);
            await workspace.SetMembership(7,(int)missingId,research.Id,true,default);
            var dna = new Api.TreeWorkspace.SegmentInput(1,1000000,2000000,10,"GRCh37","Unassigned");
            var keepSegment = await workspace.SaveSegment(7,(int)keepId,null,dna,default);
            var missingSegment = await workspace.SaveSegment(7,(int)missingId,null,dna,default);
            var replacement = Header + Person(90, "Child", "Keep", 91, 92) + Person(91, "Father", "Keep", 0, 0)
                + Person(92, "Mother", "Keep", 0, 0) + Person(90, "New", "Added", 0, 0);
            var updated = await Upload(replacement, "updated-name.csv", replaceImportId: updating.ImportId);
            Assert.True(updated.UpdatedExisting); Assert.Equal(updating.ImportId, updated.ImportId); Assert.Equal(4, updated.RowsImported);
            Assert.Equal(1, updated.ReusedTrees); Assert.Equal(1, updated.NewTrees); Assert.Equal(1, updated.InactiveTrees); Assert.Equal(0, updated.ReactivatedTrees);
            Assert.Equal(importsBefore, await Scalar("SELECT COUNT_BIG(*) FROM DNA.TreeImport"));
            Assert.Equal(otherPeople, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.FTMPersonView WHERE ImportId<>{updating.ImportId}"));
            Assert.Equal(4, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.FTMPersonView WHERE ImportId={updating.ImportId} AND Id>{oldMaxPerson} AND PersonId=Id"));
            Assert.Equal(1, await Scalar($"""
                SELECT COUNT_BIG(*) FROM DNA.FTMPersonView child
                JOIN DNA.FTMPersonView father ON father.Id=child.FatherId AND father.ImportId=child.ImportId AND father.Origin=child.Origin
                JOIN DNA.FTMPersonView mother ON mother.Id=child.MotherId AND mother.ImportId=child.ImportId AND mother.Origin=child.Origin
                WHERE child.ImportId={updating.ImportId} AND child.FirstName='Child' AND father.FirstName='Father' AND mother.FirstName='Mother'
                """));
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecord WHERE Id={keepId} AND IsActive=1 AND PersonCount=3 AND CM=12 AND Located=1 AND Origin='Lincolnshire' AND AncestryLink IS NOT NULL"));
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecord WHERE Id={missingId} AND IsActive=0 AND PersonCount=0 AND AncestryLink IS NOT NULL"));
            Assert.Equal(new[]{research.Id},(await workspace.Snapshot(7,true,default)).Trees.Single(t=>t.Id==keepId).GroupIds);
            Assert.Equal(keepSegment.Id,Assert.Single((await workspace.Detail(7,(int)keepId,default)).Segments).Id);
            Assert.Equal("Keep this research\nAcross CSV updates",(await workspace.Detail(7,(int)keepId,default)).Notes);
            Assert.Equal("Retain while inactive",(await workspace.Detail(7,(int)missingId,default)).Notes);
            Assert.DoesNotContain(await workspace.Map(7,null,false,default),s=>s.Id==missingSegment.Id);
            Assert.Contains(await workspace.Map(7,null,true,default),s=>s.Id==missingSegment.Id);
            Assert.Equal(2, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecordMapGroup WHERE ImportId={updating.ImportId} AND GroupId=100000 AND GroupName='Interested in these'"));
            Assert.Equal(3, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecordMapGroup WHERE ImportId={updating.ImportId} AND GroupName='updated-name.csv'"));
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeImport WHERE Id={updating.ImportId} AND FileName='updated-name.csv' AND Selected=1 AND DupesProcessed IS NULL AND MissingLocationsProcessed IS NULL AND GeocodingProcessed IS NULL AND CCProcessed IS NULL AND PersonsProcessed IS NOT NULL"));
            Assert.Equal(2, await Scalar("SELECT COUNT_BIG(*) FROM DNA.DupeEntries WHERE ID IN (3,4)"));
            Assert.Equal(0, await Scalar("SELECT COUNT_BIG(*) FROM DNA.DupeEntries WHERE ID IN (1,2)"));
            Assert.Equal(2, await Scalar("SELECT COUNT_BIG(*) FROM DNA.Relationships")); Assert.Equal(2, await Scalar("SELECT COUNT_BIG(*) FROM DNA.PersonOrigins"));
            Assert.Equal(2, (await importer.ImportsAsync(7, default)).Single(i => i.Id == updating.ImportId).ActiveTrees);
            Assert.DoesNotContain(await importer.ImportsAsync(8, default), i => i.Id == updating.ImportId);
            var treeList = await new MSGSharedData.Data.Services.DNAAnalyseRepository(config.Object).TreeList(
                new MSGSharedData.Domain.Entities.NonPersistent.RequestQueries.DNASearchParamObj { Limit=1000 });
            Assert.True(string.IsNullOrEmpty(treeList.Error), treeList.Error);
            Assert.DoesNotContain(treeList.rows, row => row.Id == missingId);
            Assert.Contains(treeList.rows, row => row.Id == keepId);
            var ancestryStore = new Api.AncestryLinks.SqlAncestryLinkStore(config.Object);
            Assert.DoesNotContain(await ancestryStore.Trees(7, updating.ImportId, default), tree => tree.Id == missingId);
            var exported = new List<object?[]>();
            await foreach (var row in new Api.DriveExports.SqlPersonSnapshotSource(config.Object).Rows(7, default)) exported.Add(row);
            Assert.Equal(4, exported.Count(row => Convert.ToInt32(row[2]) == updating.ImportId));

            // A failed replacement rolls back people, tree states, groups and import metadata together.
            await Assert.ThrowsAsync<SqlException>(() => Upload(Header + Person(1,"RejectPublish","Keep"), "failed.csv", replaceImportId: updating.ImportId));
            await Assert.ThrowsAsync<SqlException>(() => Upload(Header + Person(1,tree:"RejectTree"), "failed.csv", replaceImportId: updating.ImportId));
            await Assert.ThrowsAsync<CsvImportException>(() => Upload(Header, replaceImportId: updating.ImportId));
            Assert.Equal(4, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.FTMPersonView WHERE ImportId={updating.ImportId}"));
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeImport WHERE Id={updating.ImportId} AND FileName='updated-name.csv'"));
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecord WHERE Id={missingId} AND IsActive=0 AND AncestryLink IS NOT NULL"));
            var denied = await Assert.ThrowsAsync<CsvUpdateException>(() => Upload(replacement,userId:8,replaceImportId:updating.ImportId));
            Assert.Equal(404, denied.StatusCode);
            await Assert.ThrowsAsync<CsvUpdateException>(() => Upload(replacement,replaceImportId:int.MaxValue));
            await Execute("INSERT INTO DNA.TreeImport (Id,FileName,Selected,UserId) VALUES (100000,'legacy.ged',0,7);");
            await Assert.ThrowsAsync<CsvUpdateException>(() => Upload(replacement,replaceImportId:100000));

            var returned = await Upload(Header + Person(42,tree:"Missing",fatherId:0,motherId:0), "returned.csv", replaceImportId:updating.ImportId);
            Assert.Equal(1, returned.ReactivatedTrees); Assert.Equal(0, returned.NewTrees); Assert.Equal(2, returned.InactiveTrees);
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecord WHERE Id={missingId} AND IsActive=1 AND PersonCount=1 AND AncestryLink IS NOT NULL"));
            Assert.Equal(new[]{research.Id},(await workspace.Snapshot(7,true,default)).Trees.Single(t=>t.Id==missingId).GroupIds);
            Assert.Contains(await workspace.Map(7,null,false,default),s=>s.Id==missingSegment.Id);
            Assert.Equal("Retain while inactive",(await workspace.Detail(7,(int)missingId,default)).Notes);
            Assert.Equal(2, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.TreeRecordMapGroup WHERE GroupId=100000 AND ImportId={updating.ImportId}"));
            await Execute($"INSERT INTO DNA.TreeRecord (Id,Name,Origin,PersonCount,CM,Located,ImportId,UserId) VALUES (100000,'Missing','',1,0,0,{updating.ImportId},7);");
            var ambiguous = await Assert.ThrowsAsync<CsvUpdateException>(() => Upload(replacement,replaceImportId:updating.ImportId));
            Assert.Equal(409, ambiguous.StatusCode);
            Assert.Equal(1, await Scalar($"SELECT COUNT_BIG(*) FROM DNA.FTMPersonView WHERE ImportId={updating.ImportId}"));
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
