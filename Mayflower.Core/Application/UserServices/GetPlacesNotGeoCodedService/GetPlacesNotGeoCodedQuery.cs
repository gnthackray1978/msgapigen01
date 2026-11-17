using System.Collections.Generic;
using MediatR;
using Mayflower.Core.Application.Models.Read;

namespace Mayflower.Core.Application.UserServices.GetPlacesNotGeoCodedService;

public class GetPlacesNotGeoCodedQuery : IRequest<IEnumerable<PlaceModel>>
{
    public GetPlacesNotGeoCodedQuery(int amount)
    {
        Amount = amount;
    }

    public int Amount { get; private set; }
}