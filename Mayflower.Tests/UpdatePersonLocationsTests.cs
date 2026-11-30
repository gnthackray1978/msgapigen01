using FTMContextNet.Application.UserServices.UpdatePersonLocations;
using FTMContextNet.Data;
using FTMContextNet.Data.Repositories.GedImports;
using FTMContextNet.Data.Repositories.TreeAnalysis;
using FTMContextNet.Domain.Commands;
using FTMContextNet.Domain.Entities.Persistent.Cache;
using LoggingLib;
using Mayflower.Core.Data.Repositories.Places;
using Mayflower.Core.Domain.Entities.NonPersistent.Places;
using Moq.EntityFrameworkCore;
using MSG.CommonTypes;
using MSGIdent;

namespace Mayflower.Tests;

public class UpdatePersonLocationsTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void PersonSelection_UsesBothScopeFieldsAndDatabaseId(int importId)
    {
        var context = new Mock<IPersistedCacheContext>();
        context.Setup(c => c.FTMPersonView).ReturnsDbSet(new List<FTMPersonView>
        {
            Person(101, importId, 7),
            Person(102, importId + 1, 7),
            Person(103, importId, 8)
        });
        var repository = new PersistedCacheRepository(context.Object, Mock.Of<Ilog>());

        var person = Assert.Single(repository.GetPersonMapLocations(importId, 7));

        // These legacy records deliberately share PersonId=1; updates must use database Id.
        Assert.Equal(101, person.Id);
    }

    [Fact]
    public async Task Handle_UsesOwnSelectionAndKeepsThatScopeThroughWriteAndStatus()
    {
        var imports = new List<TreeImport>
        {
            new() { Id = 20, UserId = 8, Selected = true },
            new() { Id = 10, UserId = 7, Selected = true },
            new() { Id = 11, UserId = 7 }
        };
        var context = new Mock<IPersistedCacheContext>();
        context.Setup(c => c.TreeImport).ReturnsDbSet(imports);
        context.Setup(c => c.FTMPersonView).ReturnsDbSet(new List<FTMPersonView>
        {
            Person(101, 10, 7), Person(102, 11, 7), Person(103, 20, 8), Person(104, 10, 8)
        });
        var places = new Mock<IPlaceRepository>();
        places.Setup(p => p.GetCachedPlaces()).Callback(() =>
        {
            // Selection changes while the operation runs must not redirect its final status/write.
            imports[1].Selected = false;
            imports[2].Selected = true;
        }).Returns(new List<PlaceLookup>
        {
            new() { PlaceFormatted = "Irnham/Lincolnshire/England", Lat = "52.8", Lng = "-0.4" }
        });
        var auth = new Mock<IAuth>();
        auth.Setup(a => a.GetUser()).Returns(7);
        var handler = new UpdatePersonLocations(places.Object,
            new PersistedCacheRepository(context.Object, Mock.Of<Ilog>()),
            new PersistedImportCacheRepository(context.Object, Mock.Of<Ilog>()), Mock.Of<Ilog>(), auth.Object);

        var result = await handler.Handle(new UpdatePersonLocationsCommand(), CancellationToken.None);

        Assert.Equal(CommandResultType.Success, result.CommandResultType);
        context.Verify(c => c.BulkUpdatePersonLocations(
            It.Is<List<PlaceLocationDto>>(rows => rows.Count == 1 && rows[0].Id == 101
                && rows[0].BirthLat == "52.8" && rows[0].BirthLong == "-0.4"), 10, 7), Times.Once);
        Assert.NotNull(imports[1].CCProcessed);
        Assert.Null(imports[0].CCProcessed);
        Assert.Null(imports[2].CCProcessed);
        auth.Verify(a => a.GetUser(), Times.Once);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task Handle_RejectsAbsentOrAmbiguousOwnSelection(int selectedCount)
    {
        var imports = new List<TreeImport> { new() { Id = 20, UserId = 8, Selected = true } };
        imports.AddRange(Enumerable.Range(1, selectedCount)
            .Select(id => new TreeImport { Id = id, UserId = 7, Selected = true }));
        var context = new Mock<IPersistedCacheContext>();
        context.Setup(c => c.TreeImport).ReturnsDbSet(imports);
        var people = new Mock<IPersistedCacheRepository>(MockBehavior.Strict);
        var places = new Mock<IPlaceRepository>(MockBehavior.Strict);
        var auth = new Mock<IAuth>();
        auth.Setup(a => a.GetUser()).Returns(7);
        var handler = new UpdatePersonLocations(places.Object, people.Object,
            new PersistedImportCacheRepository(context.Object, Mock.Of<Ilog>()), Mock.Of<Ilog>(), auth.Object);

        var result = await handler.Handle(new UpdatePersonLocationsCommand(), CancellationToken.None);

        Assert.Equal(CommandResultType.InvalidRequest, result.CommandResultType);
        people.VerifyNoOtherCalls();
        places.VerifyNoOtherCalls();
        context.Verify(c => c.SaveChanges(), Times.Never);
    }

    [Fact]
    public async Task Handle_RejectsUnauthenticatedUserBeforeReadingSelection()
    {
        var auth = new Mock<IAuth>();
        auth.Setup(a => a.GetUser()).Returns(-1);
        var imports = new Mock<IPersistedImportCacheRepository>(MockBehavior.Strict);
        var people = new Mock<IPersistedCacheRepository>(MockBehavior.Strict);
        var places = new Mock<IPlaceRepository>(MockBehavior.Strict);
        var handler = new UpdatePersonLocations(places.Object, people.Object, imports.Object, Mock.Of<Ilog>(), auth.Object);

        var result = await handler.Handle(new UpdatePersonLocationsCommand(), CancellationToken.None);

        Assert.Equal(CommandResultType.Unauthorized, result.CommandResultType);
        imports.VerifyNoOtherCalls();
        people.VerifyNoOtherCalls();
        places.VerifyNoOtherCalls();
    }

    [Fact]
    public void CompletionStatus_CannotBeWrittenForAnotherUsersImport()
    {
        var import = new TreeImport { Id = 20, UserId = 8 };
        var context = new Mock<IPersistedCacheContext>();
        context.Setup(c => c.TreeImport).ReturnsDbSet(new List<TreeImport> { import });
        var repository = new PersistedImportCacheRepository(context.Object, Mock.Of<Ilog>());

        Assert.Throws<InvalidOperationException>(() => repository.SetCCProcessed(20, 7));

        Assert.Null(import.CCProcessed);
        context.Verify(c => c.SaveChanges(), Times.Never);
    }

    private static FTMPersonView Person(int id, int importId, int userId) => new()
    {
        Id = id, PersonId = 1, ImportId = importId, UserId = userId,
        FirstName = "Anne", Surname = "Smith", Origin = "Test tree",
        Location = "Irnham/Lincolnshire/England"
    };
}
