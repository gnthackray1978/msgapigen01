using System.Runtime.CompilerServices;
using Api.DriveExports;
using Api.TreeWorkspace;
using ConfigHelper;
using Microsoft.Data.SqlClient;
using Moq;
using Xunit;

namespace Mayflower.Tests;

public class TreeWorkspaceTests
{
    [Theory]
    [InlineData("Lincoln/Lincolnshire/England", "Lincolnshire")]
    [InlineData("Fen Stanton, Huntingdonshire,, England", "Huntingdonshire")]
    [InlineData("West Riding of Yorkshire", "Yorkshire")]
    [InlineData("Devonshire, England", "Devon")]
    [InlineData("Argyllshire, Scotland", "Argyll")]
    public void RecognisesExplicitCountyNamesAndAliases(string location, string county) =>
        Assert.Equal(new[] { county }, CountyRecognition.Names(location));

    [Theory]
    [InlineData("")]
    [InlineData("England")]
    [InlineData("Lincoln")]
    [InlineData("Kentucky")]
    [InlineData("Norfolk, Virginia, U.S.A.")]
    [InlineData("Yorkshire, Australia")]
    public void DoesNotGuessCountiesFromMissingOrUnrecognisedLocations(string location) => Assert.Empty(CountyRecognition.Names(location));

    [Fact]
    public void CountiesDeduplicatePeopleWithinACountyAndOnlyIncludeDeathAlternates()
    {
        Assert.Single(CountyRecognition.ForPerson("Lincolnshire", "Lincolnshire", "Death"));
        Assert.Equal(new[] { "Lincolnshire", "Yorkshire" }, CountyRecognition.ForPerson("Lincolnshire", "Yorkshire", "Burial"));
        Assert.Equal(new[] { "Lincolnshire" }, CountyRecognition.ForPerson("Lincolnshire", "Yorkshire", "Residence"));
        Assert.Empty(CountyRecognition.ForPerson(null, "Yorkshire", null));
    }

    private static SegmentInput Segment => new(1, 1000000, 2500000, 12.345m, "GRCh37", "Unassigned");
    [Fact]
    public void ValidatesGroupNamesAndSegmentCoordinatesWithoutConvertingBuilds()
    {
        Assert.Equal(("My research", "#AABBCC"), WorkspaceValidation.Group("  My research ", "#aabbcc"));
        Assert.Throws<ExportException>(() => WorkspaceValidation.Group("\n", "#123456"));
        Assert.Throws<ExportException>(() => WorkspaceValidation.Group("Group", "red;display:none"));
        Assert.Throws<ExportException>(() => WorkspaceValidation.Group(new string('x', 151), "#123456"));
        Assert.Equal(Segment, WorkspaceValidation.Segment(Segment));
        foreach (var invalid in new[] {
            Segment with { Chromosome=0 }, Segment with { Chromosome=24 }, Segment with { StartBp=-1 },
            Segment with { EndBp=1000000 }, Segment with { EndBp=249250622 },
            Segment with { GenomeBuild="hg19" }, Segment with { Centimorgans=0 }, Segment with { Centimorgans=1.1234m },
            Segment with { Side="Both" }, Segment with { Source=new string('x',201) }, Segment with { Notes=new string('x',1001) }
        }) Assert.Throws<ExportException>(() => WorkspaceValidation.Segment(invalid));
        Assert.Equal(155270560, WorkspaceValidation.Segment(Segment with { Chromosome=23, EndBp=155270560 }).EndBp);
        Assert.Throws<ExportException>(() => WorkspaceValidation.Segment(Segment with { Chromosome=23, GenomeBuild="GRCh38", EndBp=156040896 }));
    }

    internal static string Migration([CallerFilePath] string source="") => File.ReadAllText(Path.Combine(
        Path.GetDirectoryName(source)!, "..", "Mayflower.Core", "Data", "Sql", "20261208_AddTreeWorkspace.sql"));
    internal static string NotesMigration([CallerFilePath] string source="") => File.ReadAllText(Path.Combine(
        Path.GetDirectoryName(source)!, "..", "Mayflower.Core", "Data", "Sql", "20261208_AddTreeRecordNotes.sql"));

    [Fact]
    public void NotesPreserveFormattingAndAllowClearingButRejectMissingOrOversizedText()
    {
        var text="  Research notes\nÉlise: verify the burial.\n";
        Assert.Equal(text,WorkspaceValidation.Notes(text));
        Assert.Equal("",WorkspaceValidation.Notes(""));
        Assert.Equal(10000,WorkspaceValidation.Notes(new string('x',10000)).Length);
        Assert.Throws<ExportException>(()=>WorkspaceValidation.Notes(null));
        Assert.Throws<ExportException>(()=>WorkspaceValidation.Notes(new string('x',10001)));
    }

    [CsvLocalDbFact]
    public async Task GroupsSegmentsCountyCountsAndInactiveTreesStayScopedToTheirOwner()
    {
        var database="TreeWorkspaceTest_"+Guid.NewGuid().ToString("N");
        var masterString=@"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=30";
        await using var master=new SqlConnection(masterString);await master.OpenAsync();
        async Task Execute(SqlConnection connection,string sql) { using var command=new SqlCommand(sql,connection);await command.ExecuteNonQueryAsync(); }
        try
        {
            await Execute(master,$"CREATE DATABASE [{database}];");
            var connectionString=new SqlConnectionStringBuilder(masterString){InitialCatalog=database}.ConnectionString;
            await using var connection=new SqlConnection(connectionString);await connection.OpenAsync();
            await Execute(connection,"CREATE SCHEMA DNA;");
            await Execute(connection,"""
                CREATE TABLE DNA.TreeImport(Id int PRIMARY KEY,UserId int,FileName nvarchar(100));
                CREATE TABLE DNA.TreeRecord(Id int PRIMARY KEY,ImportId int,UserId int,Name nvarchar(100),PersonCount int,CM int,IsActive bit,AncestryLink nvarchar(500));
                CREATE TABLE DNA.TreeGroups(Id int PRIMARY KEY,ImportId int,UserId int,GroupName nvarchar(100));
                CREATE TABLE DNA.TreeRecordMapGroup(TreeId int,GroupId int,ImportId int,UserId int);
                CREATE TABLE DNA.FTMPersonView(Id int PRIMARY KEY,ImportId int,UserId int,Origin nvarchar(100),Location nvarchar(500),AltLocation nvarchar(500),AltLocationDesc nvarchar(100),SegInfo nvarchar(100));
                INSERT DNA.TreeImport VALUES(10,7,'one.csv'),(11,7,'two.csv'),(12,8,'private.csv');
                INSERT DNA.TreeRecord VALUES(100,10,7,'Alpha',3,20,1,NULL),(101,11,7,'Beta',1,12,1,NULL),(102,10,7,'Absent',0,10,0,NULL),(103,12,8,'Private tree',1,40,1,NULL);
                INSERT DNA.TreeGroups VALUES(1,10,7,'one.csv'),(2,12,8,'private.csv');
                INSERT DNA.TreeRecordMapGroup VALUES(100,1,10,7),(103,2,12,8);
                INSERT DNA.FTMPersonView VALUES
                    (1,10,7,'Alpha','Lincolnshire','Lincolnshire','Death','Imported note'),
                    (2,10,7,'Alpha','Lincolnshire','Yorkshire','Burial',NULL),
                    (3,10,7,'Alpha','','Norfolk','Residence',NULL),
                    (4,11,7,'Beta','Norfolk, Virginia, USA','','',NULL),
                    (5,12,8,'Private tree','Devon','','','Private note');
                """);
            await Execute(connection,Migration());await Execute(connection,Migration()); // The deployment script is repeatable.
            await Execute(connection,NotesMigration());await Execute(connection,NotesMigration());
            var config=new Mock<IMSGConfigHelper>();config.SetupGet(c=>c.MSGGenDB01).Returns(connectionString);
            var store=new SqlTreeWorkspace(config.Object);var ct=CancellationToken.None;
            var first=await store.SaveGroup(7,null,"Research", "#123456",ct);
            var second=await store.SaveGroup(7,null,"Review", "#654321",ct);
            var other=await store.SaveGroup(8,null,"Research", "#abcdef",ct);
            var conflict=await Assert.ThrowsAsync<ExportException>(()=>store.SaveGroup(7,null,"Research","#112233",ct));Assert.Equal(409,conflict.StatusCode);
            await store.SetMembership(7,100,first.Id,true,ct);await store.SetMembership(7,100,first.Id,true,ct);
            await store.SetMembership(7,100,second.Id,true,ct);await store.SetMembership(7,101,first.Id,true,ct);
            await store.SetMembership(7,102,first.Id,true,ct);
            async Task Denied(Func<Task> action) => Assert.Equal(404,(await Assert.ThrowsAsync<ExportException>(action)).StatusCode);
            await Denied(()=>store.SetMembership(7,103,first.Id,true,ct));
            await Denied(()=>store.SetMembership(7,100,other.Id,true,ct));
            await Denied(()=>store.SaveGroup(7,other.Id,"Changed","#123456",ct));
            await Denied(()=>store.DeleteGroup(7,other.Id,ct));
            await Denied(()=>store.Detail(7,103,ct));
            Assert.Equal("",(await store.Detail(7,100,ct)).Notes);
            var researchNotes="  Follow up Élise\n<script>plain text</script>\n";
            Assert.Equal(researchNotes,(await store.SaveNotes(7,100,researchNotes,ct)).Notes);
            Assert.Equal(researchNotes,(await store.Detail(7,100,ct)).Notes);
            Assert.Equal("",(await store.Detail(7,101,ct)).Notes);
            await Denied(()=>store.SaveNotes(8,100,"Not mine",ct));
            await Denied(()=>store.SaveNotes(7,103,"Not mine",ct));
            await Denied(()=>store.SaveNotes(7,int.MaxValue,"Missing",ct));
            await Assert.ThrowsAsync<ExportException>(()=>store.SaveNotes(7,100,null,ct));
            await Assert.ThrowsAsync<ExportException>(()=>store.SaveNotes(7,100,new string('x',10001),ct));
            Assert.Equal(researchNotes,(await store.Detail(7,100,ct)).Notes);
            await store.SaveNotes(7,100,"",ct);
            Assert.Equal("",(await store.Detail(7,100,ct)).Notes);
            await store.SaveNotes(7,102,"Inactive tree notes",ct);
            Assert.Equal("Inactive tree notes",(await store.Detail(7,102,ct)).Notes);
            var snapshot=await store.Snapshot(7,false,ct);
            Assert.Equal(2,snapshot.Trees.Count);Assert.Equal(2,snapshot.Groups.Count);
            var alpha=snapshot.Trees.Single(t=>t.Id==100);
            Assert.Equal(2,alpha.GroupIds.Count);Assert.Equal(new[]{"one.csv"},alpha.FileGroups);
            Assert.Equal(2,alpha.LocatedPeople);
            Assert.Equal(new[]{new CountyCount("Lincolnshire",2),new CountyCount("Yorkshire",1)},alpha.Counties);
            Assert.Empty(snapshot.Trees.Single(t=>t.Id==101).Counties);
            Assert.Equal(new[]{"Imported note"},(await store.Detail(7,100,ct)).ImportedSegmentNotes);
            Assert.Equal(3,(await store.Snapshot(7,true,ct)).Trees.Count);

            var segment=await store.SaveSegment(7,100,null,Segment,ct);
            await store.SaveSegment(7,101,null,Segment with { StartBp=2000000,EndBp=3000000 },ct); // Overlap on another tree is valid.
            var inactive=await store.SaveSegment(7,102,null,Segment,ct);
            await store.SaveSegment(8,103,null,Segment,ct);
            await Denied(()=>store.SaveSegment(7,103,null,Segment,ct));
            await Denied(()=>store.SaveSegment(7,101,segment.Id,Segment,ct));
            await Denied(()=>store.DeleteSegment(8,100,segment.Id,ct));
            Assert.Equal(409,(await Assert.ThrowsAsync<ExportException>(()=>store.SaveSegment(7,100,null,Segment,ct))).StatusCode);
            var edited=await store.SaveSegment(7,100,segment.Id,Segment with { Side="Maternal",Notes="Verified",GenomeBuild="GRCh38" },ct);
            Assert.Equal(segment.Id,edited.Id);Assert.Equal("Maternal",edited.Side);Assert.Equal("GRCh38",edited.GenomeBuild);
            Assert.Equal(2,(await store.Map(7,null,false,ct)).Count);
            Assert.Equal(3,(await store.Map(7,null,true,ct)).Count);
            Assert.Single(await store.Map(7,10,false,ct));
            Assert.Empty(await store.Map(7,12,true,ct));
            Assert.Equal(1,(await store.Snapshot(7,false,ct)).Trees.Single(t=>t.Id==100).SegmentCount);
            await store.SetMembership(7,100,second.Id,false,ct);
            Assert.Single((await store.Snapshot(7,false,ct)).Trees.Single(t=>t.Id==100).GroupIds);
            await store.DeleteGroup(7,first.Id,ct);
            Assert.Empty((await store.Snapshot(7,true,ct)).Trees.SelectMany(t=>t.GroupIds));
            Assert.Equal(3,(await store.Map(7,null,true,ct)).Count); // Removing a group never removes DNA segments.
            await store.DeleteSegment(7,100,segment.Id,ct);
            Assert.Empty((await store.Detail(7,100,ct)).Segments);
            await Execute(connection,"DELETE DNA.TreeRecord WHERE Id=102;");
            Assert.DoesNotContain(await store.Map(7,null,true,ct),s=>s.Id==inactive.Id); // Real tree deletion cascades.
            Assert.Single((await store.Snapshot(8,true,ct)).Groups);
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await Execute(master,$"IF DB_ID(N'{database}') IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END");
        }
    }
}
