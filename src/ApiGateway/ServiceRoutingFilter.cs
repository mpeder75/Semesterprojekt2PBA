using Yarp.ReverseProxy.Configuration;

namespace ApiGateway;

public sealed class ServiceRoutingFilter : IProxyConfigFilter
{
    private readonly ServiceRoutingSelection _selection;

    public ServiceRoutingFilter(ServiceRoutingSelection selection)
    {
        _selection = selection;
    }

    public ValueTask<ClusterConfig> ConfigureClusterAsync(
        ClusterConfig cluster, CancellationToken cancel)
        => ValueTask.FromResult(cluster);

    public ValueTask<RouteConfig> ConfigureRouteAsync(RouteConfig route, ClusterConfig? cluster, CancellationToken cancel)
    {
        // Find servicen ud fra routens metadata (service-tagget)
        var service = ServiceRouteMetadata.GetService(route);
        
        // Ruter uden service-tag røres ikke, fx catch-all til monolitten
       if (service is null)
        {
            return ValueTask.FromResult(route);
        }

        // Slå op: hvilket cluster skal servicen sendes til, ud fra feature-flaget
        var clusterId = _selection.GetClusterId(service);

        // Intet cluster: behold ruten uændret. Ellers peg ruten på det valgte cluster
        return ValueTask.FromResult(clusterId is null ? route : route with { ClusterId = clusterId });
    }
}
