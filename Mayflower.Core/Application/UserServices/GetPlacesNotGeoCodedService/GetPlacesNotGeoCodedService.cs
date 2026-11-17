using LoggingLib;
using FTMContextNet.Application.Mapping;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Mayflower.Core.Application.Models.Read;
using Mayflower.Core.Data.Repositories.Places;

namespace Mayflower.Core.Application.UserServices.GetPlacesNotGeoCodedService
{
    public class GetPlacesNotGeoCodedService : IRequestHandler<GetPlacesNotGeoCodedQuery, IEnumerable<PlaceModel>>
    {
        private readonly Ilog _outputHandler;
        private readonly IPlaceRepository _placeRepository;
        private readonly IReadModelMapper _iMapper;

        public GetPlacesNotGeoCodedService(IPlaceRepository placeRepository, Ilog outputHandler, IReadModelMapper iMapper)
        {
            _outputHandler = outputHandler;
            _placeRepository = placeRepository;
            _iMapper = iMapper;
        }
        
        public async Task<IEnumerable<PlaceModel>> Handle(GetPlacesNotGeoCodedQuery request, CancellationToken cancellationToken)
        {
            IEnumerable<PlaceModel> tp = new List<PlaceModel>();

            await Task.Run(() =>
            {
                tp = _iMapper.Map(_placeRepository
                    .GetUnknownPlacesIgnoreSearchedAlready().Take(request.Amount));
            }, cancellationToken);

            return tp;
        }
    }
}
