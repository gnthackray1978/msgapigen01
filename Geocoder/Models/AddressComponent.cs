using Newtonsoft.Json;
using System;
using System.Xml.Serialization;

namespace GoogleMapsGeocoding.Common
{
#if !PORTABLE
    [Serializable]
#endif
    public class AddressComponent
    {
        [JsonProperty("long_name")]
        [XmlElement("long_name")]
        public string LongName { get; set; } = string.Empty;

        [JsonProperty("short_name")]
        [XmlElement("short_name")]
        public string ShortName { get; set; } = string.Empty;

        [JsonProperty("types")]
        [XmlElement("type")]
        public string[] Types { get; set; } = Array.Empty<string>();
    }
}