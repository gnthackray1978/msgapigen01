using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using FTMContextNet.Data.Repositories;
using Mayflower.Core.Data.Repositories.Places;
using Mayflower.Core.Domain.Formatting;
using Mayflower.Core.Domain.Caching;
using Mayflower.Core.Domain.Entities.NonPersistent.Places;

namespace Mayflower.Tests.PlaceServices;

public class PlaceLookupCacheTests
{
    [Theory]
    [InlineData("Irnham/Lincolnshire/England")]
    [InlineData("Irnham, Lincolnshire, England")]
    public void Search_ReturnsCachedCoordinates_WhenFormattedPlaceMatches(string place)
    {

        var mockPersistedCacheRepository = new Mock<IPlaceRepository>();
        
        var placeLookups = new List<PlaceLookup>()
        {
            new() { PlaceId = 3, Place = @"/Ahorlton-upon-Medlock, Manchester, Lancashire, England|//", PlaceFormatted = @"AhorltonuponMedlock/Manchester/Lancashire/England", Lat ="5", Lng = "6"},
            new() { PlaceId = 0, Place = @"/Irnham, Lincolnshire, England|/0.9218253/-0.008145452", PlaceFormatted = @"Irnham/Lincolnshire/England", Lat ="1", Lng = "2"},
            new() { PlaceId = 1, Place = @"//Beswick/Lancashire//England/1668440/0.9332857/-0.03845536", PlaceFormatted = @"Bingstead/Northamptonshire/England", Lat ="3", Lng = "4"},
            new() { PlaceId = 2, Place = @"/Dhorlton-upon-Medlock, Manchester, Lancashire, England|//", PlaceFormatted = @"DhorltonuponMedlock/Manchester/Lancashire/England", Lat ="5", Lng = "6"}
        };


        mockPersistedCacheRepository
            .Setup(s => s.GetCachedPlaces())
            .Returns(placeLookups);

        var plc = new PlaceLookupCache(mockPersistedCacheRepository.Object, new PlaceNameFormatter());
        
        plc.Load();

        var f = plc.Search(place);

        Assert.NotNull(f);
        f.PlaceId.Should().Be(0);
        f.Lat.Should().Be("1");
        f.Lng.Should().Be("2");
    }

    [Theory]
    [InlineData("Aardvark/England")]
    [InlineData("Cambridge/England")]
    [InlineData("Irnha")]
    [InlineData("Irnham/Lincolnshire/England/Unknown")]
    [InlineData("York/England")]
    [InlineData("")]
    [InlineData("///")]
    public void Search_ReturnsNoMatch_WhenPlaceIsNotCached(string place)
    {
        var repository = new Mock<IPlaceRepository>();
        repository.Setup(r => r.GetCachedPlaces()).Returns(new List<PlaceLookup>
        {
            new() { PlaceFormatted = "Irnham/Lincolnshire/England", Lat = "1", Lng = "2" },
            new() { PlaceFormatted = "Bingstead/Northamptonshire/England", Lat = "3", Lng = "4" }
        });
        var cache = new PlaceLookupCache(repository.Object, new PlaceNameFormatter());
        cache.Load();

        Assert.Null(cache.Search(place));
    }

    [Fact]
    public void Search_ReturnsNoMatch_WhenCacheIsEmpty()
    {
        var repository = new Mock<IPlaceRepository>();
        repository.Setup(r => r.GetCachedPlaces()).Returns(new List<PlaceLookup>());
        var cache = new PlaceLookupCache(repository.Object, new PlaceNameFormatter());
        cache.Load();

        Assert.Null(cache.Search("Irnham/Lincolnshire/England"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("///")]
    public void Search_ReturnsNoMatch_ForBlankPlaceEvenWhenCacheContainsBlankEntry(string place)
    {
        var repository = new Mock<IPlaceRepository>();
        repository.Setup(r => r.GetCachedPlaces()).Returns(new List<PlaceLookup>
        {
            new() { PlaceFormatted = "", Lat = "1", Lng = "2" }
        });
        var cache = new PlaceLookupCache(repository.Object, new PlaceNameFormatter());
        cache.Load();

        Assert.Null(cache.Search(place));
    }

    [Fact]
    public void Place_ShouldBeFound_WhenPlaceSearchedFor()
    {
        var mockPersistedCacheRepository = new Mock<IPlaceRepository>();
        
        var placeLookups = new List<PlaceLookup>()
        {
            new() { PlaceId = 0, Place = @"/Wood Ditton, Cambridgeshire, England|//", PlaceFormatted = @"Wood Ditton/Cambridgeshire/England", Lat ="1", Lng = "2"},
            new() { PlaceId = 1, Place = @"Woodditton/Cambridgeshire//England/1657933/0.9110134/0.007480481", PlaceFormatted = @"WoodDitton/Cambridge/England", Lat ="3", Lng = "4"},
            new() { PlaceId = 2, Place = @"/Wood Ditton, Cambridge, England |//", PlaceFormatted = @"Woodditton/Cambridgeshire/England", Lat ="5", Lng = "6"},
            new() { PlaceId = 0, Place = @"/Wood Ditton, Cambridgeshire, England|//", PlaceFormatted = @"Wood Ditton/Cambridge/England", Lat ="1", Lng = "2"},
            new() { PlaceId = 1, Place = @"/ Woodditton, Cambridge, England |//", PlaceFormatted = @"Wood Ditton", Lat ="3", Lng = "4"},
            new() { PlaceId = 2, Place = @"Woodditton, Cambridgeshire, England", PlaceFormatted = @"Woodditton/Cambridgeshire/England", Lat ="5", Lng = "6"},
            new() { PlaceId = 2, Place = @"Wood Ditton, Cambridge, England", PlaceFormatted = @"Wood Ditton/Cambridge/England", Lat ="5", Lng = "6"}
            
        };

        mockPersistedCacheRepository
            .Setup(s => s.GetCachedPlaces())
            .Returns(placeLookups);

        var plc = new PlaceLookupCache(mockPersistedCacheRepository.Object, new PlaceNameFormatter());

        plc.Load();

        var testLocations = new List<string>()
        {
            //"Woodditton, Cambridgeshire, England",
            //"Wood Ditton, Cambridge, England",
            //"Wood Ditton, Cambridge, England",
            //"Wood Ditton, Cambridgeshire, England",
            //"Wood Ditton, Cambridge, England",
            //"Wood Ditton, Cambridgeshire, England",
            //"Wood Ditton, Cambridge, England",
            //"Wood Ditton, Cambridgeshire, England",
            "Wood Ditton, Cambridge, England",
            "Wood Ditton, Cambridge, England",
            "Wood Ditton, Cambridge, England",
            "Wood Ditton, Cambridge, England",
            "Wood Ditton, Cambridge, England",
            "Wood Ditton",
            "Wood Ditton, Cambridge, England",
            "Wood Ditton, Cambridgeshire, England",
            "Woodditton, Cambridge, England"
        };

        foreach (var l in testLocations)
        {
            TestLocation(plc, l);
        }

       
    }

    private static void TestLocation(PlaceLookupCache plc, string test)
    {
        var f = plc.Exists(test);

        if (!f)
        {
            Debug.WriteLine("x");
        }

        f.Should().Be(true);
    }
}

public class PlaceLibCoordCacheTests
{
    [Fact]
    public void String_ShouldBeCorrectCounty_WhenTownSearchedFor()
    {
        var places = new List<PlaceSearchCoordSubset>()
        {
            new() { Id = 0, Placesort = "hunsingore", Ctyhistnm = "Lincolnshire", Lat ="1", Long = "2"},
            new() { Id = 1, Placesort = "hunsingore", Ctyhistnm = "Yorkshire", Lat ="3", Long = "4"},
            new() { Id = 2, Placesort = "fredblogs", Ctyhistnm = "Lincolnshire", Lat ="5", Long = "6"}
        };

        var counties = new List<CountyDto>()
        {
            new (){Country = "",County = "yorkshire"}
        };

        var mockPersistedCacheRepository = new Mock<IPlaceRepository>();

        mockPersistedCacheRepository
            .Setup(s => s.GetCounties(true))
            .Returns(counties);

        mockPersistedCacheRepository
            .Setup(s => s.GetPlaceLibCoords())
            .Returns(places);

        var cs = new PlaceLibCoordCache(mockPersistedCacheRepository.Object, new PlaceNameFormatter());

        List<string> searchTargets = new List<string>() 
            { "tockwith", "hunsingore" };


        var y = cs.Search(searchTargets, "Yorkshire");


        Assert.NotNull(y);
        y.Id.Should().Be(1);
    }

    [Fact]
    public void Exception_ShouldBeThrown_WhenCountiesAllLowercase()
    {
        var places = new List<PlaceSearchCoordSubset>()
        {
            new() { Id = 0, Placesort = "hunsingore", Ctyhistnm = "Yorkshire", Lat ="1", Long = "2"},
            new() { Id = 1, Placesort = "york", Ctyhistnm = "Yorkshire", Lat ="3", Long = "4"},
            new() { Id = 2, Placesort = "fredblogs", Ctyhistnm = "Lincolnshire", Lat ="5", Long = "6"}

        };

        var counties = new List<CountyDto>()
        {
            new (){Country = "",County = "Yorkshire"}
        };

        var mockPersistedCacheRepository = new Mock<IPlaceRepository>();

        mockPersistedCacheRepository
            .Setup(s => s.GetCounties(true))
            .Returns(counties);

        mockPersistedCacheRepository
            .Setup(s => s.GetPlaceLibCoords())
            .Returns(places);

        Action a = () => new PlaceLibCoordCache(mockPersistedCacheRepository.Object, new PlaceNameFormatter());       // null is an invalid argument
        
        a.Should().Throw<InvalidDataException>().WithMessage("Counties collection should be all lowercase");
    }


    [Fact]
    public void String_ShouldBeExpectedValue_WhenSearchedForValuePresent()
    {
        var places = new List<PlaceSearchCoordSubset>()
        {
            new() { Id = 0, Placesort = "hunsingore", Ctyhistnm = "Yorkshire", Lat ="1", Long = "2"},
            new() { Id = 1, Placesort = "york", Ctyhistnm = "Yorkshire", Lat ="3", Long = "4"},
            new() { Id = 2, Placesort = "fredblogs", Ctyhistnm = "Lincolnshire", Lat ="5", Long = "6"}
        };

        var counties = new List<CountyDto>()
        {
            new (){Country = "",County = "yorkshire"}
        };

        var mockPersistedCacheRepository = new Mock<IPlaceRepository>();

        mockPersistedCacheRepository
            .Setup(s => s.GetCounties(true))
            .Returns(counties);

        mockPersistedCacheRepository
            .Setup(s => s.GetPlaceLibCoords())
            .Returns(places);

        var searchTargets = new List<string>()
            { "tockwith", "hunsingore" };

        var x = new PlaceLibCoordCache(mockPersistedCacheRepository.Object, new PlaceNameFormatter());  

        var y = x.Search(searchTargets, "yorkshire");

        Assert.NotNull(y);
        y.Id.Should().Be(0);
    }


    [Fact]
    public void String_ShouldBeExpectedValue_WhenSearchedForCountyValuePresent()
    {
        var places = new List<PlaceSearchCoordSubset>()
        {
            new() { Id = 0, Placesort = "hunsingore", Ctyhistnm = "Yorkshire", Lat ="1", Long = "2"},
            new() { Id = 1, Placesort = "york", Ctyhistnm = "Yorkshire", Lat ="3", Long = "4"},
            new() { Id = 2, Placesort = "fredblogs", Ctyhistnm = "Lincolnshire", Lat ="5", Long = "6"}
        };

        var counties = new List<CountyDto>()
        {
            new (){Country = "",County = "yorkshire"}
        };

        var mockPersistedCacheRepository = new Mock<IPlaceRepository>();

        mockPersistedCacheRepository
            .Setup(s => s.GetCounties(true))
            .Returns(counties);

        mockPersistedCacheRepository
            .Setup(s => s.GetPlaceLibCoords())
            .Returns(places);

        var searchTargets = new List<string>()
            { "tockwith", "hunsingore" };

        var x = new PlaceLibCoordCache(mockPersistedCacheRepository.Object, new PlaceNameFormatter());

        var y = x.Search(searchTargets, "tockwith, yorkshire, england");

        Assert.NotNull(y);
        y.Id.Should().Be(0);
    }
}
