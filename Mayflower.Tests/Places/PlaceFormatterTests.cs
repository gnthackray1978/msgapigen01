using Mayflower.Core.Domain.Formatting;
using Mayflower.Core.Domain.Caching;
using Mayflower.Core.Domain.Entities.NonPersistent.Places;

namespace Mayflower.Tests.PlaceServices;

public class PlaceFormatterTests
{
    [Fact]
    public void String_ShouldBeCorrectFormat_WhenFormatCalled()
    {
        var cs = new PlaceNameFormatter();

        var x = cs.Format("fred");

        x.Should().Be("fred");
    }
}