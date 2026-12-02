using System.Text;
using FTMContextNet.Application.UserServices.CreatePersonLocationsInCache;
using FTMContextNet.Application.UserServices.UpdatePersonLocations;
using FTMContextNet.Data;
using FTMContextNet.Data.Repositories.GedImports;
using FTMContextNet.Data.Repositories.TreeAnalysis;
using FTMContextNet.Domain.Caching;
using FTMContextNet.Domain.Commands;
using FTMContextNet.Domain.Entities.Persistent.Cache;
using LoggingLib;
using Mayflower.Core.Data.Repositories.Places;
using Mayflower.Core.Domain.Caching;
using Mayflower.Core.Domain.Entities.NonPersistent.Places;
using Mayflower.Core.Domain.Formatting;
using Moq.EntityFrameworkCore;
using MSG.CommonTypes;
using MSGIdent;
using MSGSharedData.Data.Imports;

namespace Mayflower.Tests;

public class CoordinatePreservationTests
{
    [Theory]
    [InlineData("52.12", "-0.23")]
    [InlineData("0", "0")]
    [InlineData("0", "12")]
    [InlineData("52", "0")]
    public async Task SuppliedCsvCoordinates_SkipCacheAdmissionLoadingAndCoordinateWrites(string lat, string lng)
    {
        var csv = "PersonId,Forename,Surname,FatherId,MotherId,BirthYear,BirthLocation,Lat,Long,SubTreeName,Lineage,SegInfo,Source,SubGroup\n"
            + $"1,Anne,Smith,0,0,1800,Irnham/Lincolnshire/England,{lat},{lng},Tree,,,,\n";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var people = new List<FTMPersonView>();
        await foreach (var row in PersonCsvReader.ReadAsync(stream))
        {
            row.Id = 101;
            row.ImportId = 10;
            row.UserId = 7;
            people.Add(row);
        }
        var original = Assert.Single(people);
        var originalLat = original.Lat;
        var originalLng = original.Lng;
        var context = Context(people);
        var repository = new PersistedCacheRepository(context.Object, Mock.Of<Ilog>());
        Assert.Empty(repository.MakePlaceRecordCache(10));
        Assert.Empty(repository.GetPersonMapLocations(10, 7));

        var imports = Imports();
        var places = new Mock<IPlaceRepository>(MockBehavior.Strict);
        var lookup = new Mock<IPlaceLookupCache>(MockBehavior.Strict);
        var library = new Mock<IPlaceLibCoordCache>(MockBehavior.Strict);
        var libraryCreated = false;
        var addHandler = new CreatePersonLocationsInCache(places.Object, imports.Object, () =>
            {
                libraryCreated = true;
                return library.Object;
            },
            new PersonPlaceCache(repository, imports.Object, new PlaceNameFormatter()), lookup.Object,
            Auth(), Mock.Of<Ilog>());
        var applyHandler = new UpdatePersonLocations(places.Object, repository, imports.Object, Mock.Of<Ilog>(), Auth());

        Assert.Equal(CommandResultType.Success,
            (await addHandler.Handle(new CreatePersonLocationsCommand(), CancellationToken.None)).CommandResultType);
        Assert.Equal(CommandResultType.Success,
            (await applyHandler.Handle(new UpdatePersonLocationsCommand(), CancellationToken.None)).CommandResultType);

        places.VerifyNoOtherCalls();
        lookup.VerifyNoOtherCalls();
        library.VerifyNoOtherCalls();
        Assert.False(libraryCreated);
        context.Verify(c => c.BulkUpdatePersonLocations(It.IsAny<List<PlaceLocationDto>>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        Assert.Equal(originalLat, original.Lat);
        Assert.Equal(originalLng, original.Lng);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void LegacyCoordinates_ArePreservedIndependentlyForEachLocation(bool primaryPresent, bool alternatePresent)
    {
        var person = Person(101);
        // Legacy rows can contain coordinates even though LocationsCached is false.
        person.Lat = primaryPresent ? 52 : 0;
        person.Lng = primaryPresent ? -1 : 0;
        person.AltLocation = "Burial/County/England";
        person.AltLat = alternatePresent ? 51 : 0;
        person.AltLong = alternatePresent ? 1 : 0;
        var repository = new PersistedCacheRepository(Context(new List<FTMPersonView> { person }).Object, Mock.Of<Ilog>());

        var places = repository.MakePlaceRecordCache(10);
        Assert.Equal(!primaryPresent, places.Contains(person.Location));
        Assert.Equal(!alternatePresent, places.Contains(person.AltLocation));
        var candidates = repository.GetPersonMapLocations(10, 7);
        if (primaryPresent && alternatePresent) Assert.Empty(candidates);
        else
        {
            var candidate = Assert.Single(candidates);
            Assert.Equal(!primaryPresent, candidate.NeedsPrimaryCoordinates);
            Assert.Equal(!alternatePresent, candidate.NeedsAlternateCoordinates);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CacheAdmission_ConstructsLibraryOnlyForANewPlace(bool alreadyCached)
    {
        var places = new Mock<IPlaceRepository>();
        var lookup = new Mock<IPlaceLookupCache>();
        lookup.Setup(c => c.Exists(It.IsAny<string>())).Returns(alreadyCached);
        var library = new Mock<IPlaceLibCoordCache>();
        var libraryCreations = 0;
        var handler = new CreatePersonLocationsInCache(places.Object, Imports().Object, () =>
            {
                libraryCreations++;
                return library.Object;
            },
            new PersonPlaceCache(new List<string> { "Irnham/Lincolnshire/England" }, new PlaceNameFormatter()),
            lookup.Object, Auth(), Mock.Of<Ilog>());

        await handler.Handle(new CreatePersonLocationsCommand(), CancellationToken.None);

        Assert.Equal(alreadyCached ? 0 : 1, libraryCreations);
        places.Verify(p => p.InsertPlacesIntoCache(It.IsAny<IEnumerable<Mayflower.Core.Domain.Entities.Persistent.Places.PlaceCache>>()),
            alreadyCached ? Times.Never() : Times.Once());
    }

    [Fact]
    public async Task Apply_StagesOnlyTheMissingLocationPairs()
    {
        var primaryKnown = Person(101);
        primaryKnown.Lat = 52;
        primaryKnown.Lng = -1;
        primaryKnown.LocationsCached = true;
        primaryKnown.AltLocation = "Burial/County/England";
        var alternateKnown = Person(102);
        alternateKnown.AltLocation = "Burial/County/England";
        alternateKnown.AltLat = 51;
        alternateKnown.AltLong = 1;
        var unknown = Person(103);
        unknown.Location = "Unknown/County/England";
        var context = Context(new List<FTMPersonView> { primaryKnown, alternateKnown, unknown });
        var places = new Mock<IPlaceRepository>();
        places.Setup(p => p.GetCachedPlaces()).Returns(new List<PlaceLookup>
        {
            new() { PlaceFormatted = primaryKnown.Location, Lat = "52.8", Lng = "-0.4" },
            new() { PlaceFormatted = primaryKnown.AltLocation, Lat = "53.1", Lng = "0.2" }
        });
        var handler = new UpdatePersonLocations(places.Object,
            new PersistedCacheRepository(context.Object, Mock.Of<Ilog>()), Imports().Object, Mock.Of<Ilog>(), Auth());
        List<PlaceLocationDto>? written = null;
        context.Setup(c => c.BulkUpdatePersonLocations(It.IsAny<List<PlaceLocationDto>>(), 10, 7))
            .Callback<List<PlaceLocationDto>, int, int>((rows, _, _) => written = rows);

        await handler.Handle(new UpdatePersonLocationsCommand(), CancellationToken.None);

        Assert.NotNull(written);
        Assert.Equal(2, written.Count);
        var first = Assert.Single(written, r => r.Id == 101);
        Assert.False(first.UpdateBirthCoordinates);
        Assert.True(first.UpdateAltCoordinates);
        Assert.Equal("53.1", first.AltLat);
        var second = Assert.Single(written, r => r.Id == 102);
        Assert.True(second.UpdateBirthCoordinates);
        Assert.False(second.UpdateAltCoordinates);
        Assert.Equal("52.8", second.BirthLat);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("52.8", "")]
    [InlineData("invalid", "-0.4")]
    [InlineData("91", "0")]
    [InlineData("0", "181")]
    public async Task Apply_DoesNotWriteIncompleteOrInvalidCacheCoordinates(string lat, string lng)
    {
        var person = Person(101);
        var context = Context(new List<FTMPersonView> { person });
        var places = new Mock<IPlaceRepository>();
        places.Setup(p => p.GetCachedPlaces()).Returns(new List<PlaceLookup>
        {
            new() { PlaceFormatted = person.Location, Lat = lat, Lng = lng }
        });
        var handler = new UpdatePersonLocations(places.Object,
            new PersistedCacheRepository(context.Object, Mock.Of<Ilog>()), Imports().Object, Mock.Of<Ilog>(), Auth());

        await handler.Handle(new UpdatePersonLocationsCommand(), CancellationToken.None);

        context.Verify(c => c.BulkUpdatePersonLocations(It.IsAny<List<PlaceLocationDto>>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    private static Mock<IPersistedCacheContext> Context(List<FTMPersonView> people)
    {
        var context = new Mock<IPersistedCacheContext>();
        context.Setup(c => c.FTMPersonView).ReturnsDbSet(people);
        return context;
    }

    private static Mock<IPersistedImportCacheRepository> Imports()
    {
        var imports = new Mock<IPersistedImportCacheRepository>();
        imports.Setup(i => i.GetCurrentImportId()).Returns(10);
        imports.Setup(i => i.GetCurrentImportId(7)).Returns(10);
        return imports;
    }

    private static IAuth Auth()
    {
        var auth = new Mock<IAuth>();
        auth.Setup(a => a.GetUser()).Returns(7);
        return auth.Object;
    }

    private static FTMPersonView Person(int id) => new()
    {
        Id = id, PersonId = id, ImportId = 10, UserId = 7,
        FirstName = "Anne", Surname = "Smith", Origin = "Tree", Location = "Irnham/Lincolnshire/England"
    };
}
