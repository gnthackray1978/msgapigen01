using MediatR;
using MSG.CommonTypes;
using Mayflower.Core.Domain.Caching;

namespace Mayflower.Core.Domain.Commands;

public class UpdatePlaceGeoDataCommand : IRequest<CommandResult>
{
    public UpdatePlaceGeoDataCommand(int amount, int delay)
    {
        Amount = amount;
        Delay = delay;
    }

    public int Amount { get; private set; }

    public int Delay { get; private set; }
}