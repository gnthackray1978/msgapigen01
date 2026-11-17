using ConfigHelper;
using Mayflower.Core.Data.Contexts;
using Mayflower.Core.Domain.Entities.Persistent.Places;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Moq;
using Xunit;

namespace Mayflower.Tests.PlaceServices;

public class PlacePersistenceMappingTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IntegratedContexts_PreserveProviderTablesAndColumnMappings(bool sqlServer)
    {
        var config = new Mock<IMSGConfigHelper>();
        config.SetupGet(value => value.MSGGenDB01)
            .Returns("Server=localhost;Database=MappingOnly;Integrated Security=true;TrustServerCertificate=true");
        config.SetupGet(value => value.PlaceConString).Returns("Data Source=:memory:");

        // Inspect EF metadata only: no database connection is opened.
        using DbContext context = sqlServer
            ? new AzurePlacesContext(config.Object)
            : new SQLitePlacesContext(config.Object);

        Assert.Equal(sqlServer ? "Microsoft.EntityFrameworkCore.SqlServer" : "Microsoft.EntityFrameworkCore.Sqlite",
            context.Database.ProviderName);
        var places = context.Model.FindEntityType(typeof(Places));
        var cache = context.Model.FindEntityType(typeof(PlaceCache));
        Assert.NotNull(places);
        Assert.NotNull(cache);
        Assert.Equal("Places", places!.GetTableName());
        Assert.Equal("PlaceCache", cache!.GetTableName());
        Assert.Equal(sqlServer ? "UKP" : null, places.GetSchema());
        Assert.Equal(sqlServer ? "UKP" : null, cache.GetSchema());
        Assert.Equal(ValueGenerated.Never, places.FindProperty(nameof(Places.Id))!.ValueGenerated);
        Assert.Equal(sqlServer ? ValueGenerated.Never : ValueGenerated.OnAdd,
            cache.FindProperty(nameof(PlaceCache.Id))!.ValueGenerated);

        var table = StoreObjectIdentifier.Table(places.GetTableName()!, places.GetSchema());
        Assert.Equal("id", places.FindProperty(nameof(Places.Id))!.GetColumnName(table));
        Assert.Equal("ctyhistnm", places.FindProperty(nameof(Places.Ctyhistnm))!.GetColumnName(table));
        Assert.Equal("lat", places.FindProperty(nameof(Places.Lat))!.GetColumnName(table));
        Assert.Equal("long", places.FindProperty(nameof(Places.Long))!.GetColumnName(table));
    }
}
