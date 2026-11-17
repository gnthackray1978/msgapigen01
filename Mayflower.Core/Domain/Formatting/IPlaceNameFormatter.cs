namespace Mayflower.Core.Domain.Formatting;

public interface IPlaceNameFormatter
{
    string? ValidateSupportedNation(string place, char placeMarker = '/');
    string Format(string place);
    string FormatComponent(string place);
}