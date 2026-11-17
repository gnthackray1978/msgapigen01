using System.Collections.Generic;

namespace Mayflower.Core.Application.Models.Read
{
    public class ResultModel
    {
        public IEnumerable<PlaceModel> Results { get; set; } = Array.Empty<PlaceModel>();
    }
}
