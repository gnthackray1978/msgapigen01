#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Geocoder;

namespace Api.TreeWorkspace;

public static class CountyRecognition
{
    // Explicit historic county names, not town-to-county guesses or geocoding calls.
    // Catalogue: https://realcounties.com/county-index/
    // Scottish names/aliases: https://www.scotlandspeople.gov.uk/help-and-support/guides/counties-cities-and-burghs
    private static readonly string[] Additional = {
        "Anglesey","Brecknockshire","Caernarfonshire","Cardiganshire","Carmarthenshire","Denbighshire","Flintshire","Glamorgan","Merionethshire","Monmouthshire","Montgomeryshire","Pembrokeshire","Radnorshire",
        "Aberdeenshire","Angus","Argyll","Ayrshire","Banffshire","Berwickshire","Buteshire","Caithness","Clackmannanshire","Dumfriesshire","Dunbartonshire","East Lothian","Fife","Inverness-shire","Kincardineshire","Kinross-shire","Kirkcudbrightshire","Lanarkshire","Midlothian","Moray","Nairnshire","Orkney","Peeblesshire","Perthshire","Renfrewshire","Ross and Cromarty","Roxburghshire","Selkirkshire","Shetland","Stirlingshire","Sutherland","West Lothian","Wigtownshire",
        "Antrim","Armagh","Carlow","Cavan","Clare","Cork","Donegal","Down","Dublin","Fermanagh","Galway","Kerry","Kildare","Kilkenny","Laois","Leitrim","Limerick","Londonderry","Longford","Louth","Mayo","Meath","Monaghan","Offaly","Roscommon","Sligo","Tipperary","Tyrone","Waterford","Westmeath","Wexford","Wicklow"
    };
    private static readonly Dictionary<string,string> Aliases = BuildAliases();
    private static Dictionary<string,string> BuildAliases()
    {
        var result=EnglishHistoricCounties.Get.Concat(Additional).Distinct().ToDictionary(Normalize,name=>name,StringComparer.Ordinal);
        void Alias(string name,params string[] variants){foreach(var variant in variants)result[Normalize(variant)]=name;}
        Alias("Argyll","Argyllshire");Alias("Angus","Forfarshire");Alias("Moray","Morayshire","Elginshire");
        Alias("Inverness-shire","Invernessshire");Alias("Kinross-shire","Kinrossshire");Alias("Peeblesshire","Peebleshire");
        Alias("Dunbartonshire","Dumbartonshire");Alias("Brecknockshire","Breconshire");Alias("Caernarfonshire","Carnarvonshire");
        Alias("Glamorgan","Glamorganshire");Alias("Londonderry","Derry");Alias("Laois","Queens County","Queen's County");Alias("Offaly","Kings County","King's County");
        Alias("Yorkshire","East Yorkshire","West Yorkshire","North Yorkshire","South Yorkshire","East Riding of Yorkshire","West Riding of Yorkshire","North Riding of Yorkshire");
        Alias("Sussex","East Sussex","West Sussex");Alias("Devon","Devonshire");Alias("Dorset","Dorsetshire");
        return result;
    }
    private static string Normalize(string value)=>Regex.Replace(value.ToLowerInvariant(),@"[^\p{L}\p{N}]+"," ").Trim();
    public static IReadOnlyCollection<string> Names(string? location)
    {
        if(string.IsNullOrWhiteSpace(location))return Array.Empty<string>();
        var normalized=" "+Normalize(location)+" ";
        // These are UK/Ireland county groups; a city such as Norfolk, Virginia must not create a UK county membership.
        if(Regex.IsMatch(normalized,@"\b(usa|u s a|united states|canada|australia|new zealand|south africa)\b"))return Array.Empty<string>();
        return Aliases.Where(pair=>normalized.Contains(" "+pair.Key+" ",StringComparison.Ordinal)).Select(pair=>pair.Value).Distinct().ToArray();
    }
    public static IReadOnlyCollection<string> ForPerson(string? birth,string? alternate,string? description)
    {
        var counties=Names(birth).ToHashSet(StringComparer.Ordinal);
        if(Regex.IsMatch(description??"",@"\b(death|died|burial|buried|buri)\b",RegexOptions.IgnoreCase))counties.UnionWith(Names(alternate));
        return counties;
    }
}
