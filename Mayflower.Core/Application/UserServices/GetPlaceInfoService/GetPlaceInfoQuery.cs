using MediatR;
using Mayflower.Core.Application.Models.Read;

namespace Mayflower.Core.Application.UserServices.GetPlaceInfoService;

public class GetPlaceInfoQuery : IRequest<PlaceInfoModel>
{

}