using Api.Controllers;
using Api.Hub;
using Microsoft.AspNetCore.SignalR;
using Moq;
using Xunit;

namespace Mayflower.Tests;

public class ApiNotificationTests
{
    [Theory]
    [InlineData(0, "announce")]
    [InlineData(1, "refresh")]
    [InlineData(2, "crud")]
    public void Output_ReachesBothCurrentAndLegacyClients(int subtype, string currentEvent)
    {
        var client = new Mock<IClientProxy>();
        client.Setup(proxy => proxy.SendCoreAsync(It.IsAny<string>(), It.IsAny<object[]>(),
            It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        var clients = new Mock<IHubClients>();
        clients.SetupGet(value => value.All).Returns(client.Object);
        var hub = new Mock<IHubContext<MsgNotificationHub>>();
        hub.SetupGet(value => value.Clients).Returns(clients.Object);

        new OutputHandler(hub.Object).WriteLine("Import progress", subtype);

        foreach (var eventName in new[] { "Notify", currentEvent })
        {
            client.Verify(proxy => proxy.SendCoreAsync(eventName,
                It.Is<object[]>(values => values.Length == 1 && (string)values[0] == "Import progress"),
                It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
