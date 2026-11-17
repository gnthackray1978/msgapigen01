using System.Collections.Generic;
using MediatR;
using Mayflower.Core.Application.Models.Read;

namespace Mayflower.Core.Application.UserServices.GetUnknownPlacesSearchedAlreadyService;

public class GetUnknownPlacesSearchedAlreadyQuery : IRequest<IEnumerable<PlaceModel>>
{
    public GetUnknownPlacesSearchedAlreadyQuery(int amount)
    {
        Amount = amount;
    }

    public int Amount { get; private set; }
}