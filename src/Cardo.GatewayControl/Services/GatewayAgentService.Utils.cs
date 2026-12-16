namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayAgentService
{
    private static string Truncate(string value, int max)
        => value.Length <= max ? value : value[..max];
}
