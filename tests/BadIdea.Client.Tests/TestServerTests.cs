namespace BadIdea.Client.Tests;

public class TestServerTests
{
    /// <summary>A test server must not take the port of a demo server (5080) or the port of another test run.</summary>
    [Fact]
    public void A_test_server_listens_on_a_free_loopback_port()
    {
        using var server = new TestServer();
        Assert.Equal("127.0.0.1", server.Address.Host);
        Assert.NotEqual(5080, server.Address.Port);
        Assert.True(server.Address.Port > 0);
    }
}
