using System.Net;
using Mono.Nat;

namespace Bounding.Net;

public enum RouterState
{
    /// <summary>Still asking around for a router.</summary>
    Searching,

    /// <summary>The router passes the port on to this computer.</summary>
    Open,

    /// <summary>There is a router, but it does not open ports for programs.</summary>
    Refused,

    /// <summary>No router answered.</summary>
    NotFound,

    /// <summary>The router has no address of its own on the internet, so opening its port helps nobody.</summary>
    SharedAddress,
}

/// <summary>
/// Asks the router at home to pass a UDP port on to this computer, so that a player from the
/// internet can reach a host behind it. Routers allow this over UPnP or NAT-PMP, if their owner
/// has not switched it off. Everything happens in the background; <see cref="State"/> tells how far it is.
/// </summary>
public sealed class RouterPort : IDisposable
{
    private const int LeaseSeconds = 3600;
    private const string Name = "Bounding";

    private readonly object _gate = new();
    private readonly int _port;
    private readonly Timer _patience;
    private Timer? _renewal;
    private INatDevice? _device;
    private Mapping? _mapping;
    private RouterState _state = RouterState.Searching;
    private IPAddress? _address;
    private int _publicPort;
    private bool _isClosed;

    private RouterPort(int port, TimeSpan patience)
    {
        _port = _publicPort = port;
        _patience = new Timer(_ => GiveUp(), null, patience, Timeout.InfiniteTimeSpan);
    }

    public RouterState State
    {
        get { lock (_gate) return _state; }
    }

    /// <summary>The address of the router on the internet, as far as it told.</summary>
    public IPAddress? Address
    {
        get { lock (_gate) return _address; }
    }

    /// <summary>The port on the router, which differs from the own one when that was taken there.</summary>
    public int PublicPort
    {
        get { lock (_gate) return _publicPort; }
    }

    /// <summary>Begins to ask. Never throws; a network without a router ends as <see cref="RouterState.NotFound"/>.</summary>
    public static RouterPort Open(int port, TimeSpan? patience = null)
    {
        var router = new RouterPort(port, patience ?? TimeSpan.FromSeconds(8));
        try
        {
            NatUtility.DeviceFound += router.Found;
            NatUtility.StartDiscovery();
        }
        catch (Exception)
        {
            // No network card, no multicast, no permission: all the same to the player.
            router.GiveUp();
        }
        return router;
    }

    public void Dispose()
    {
        INatDevice? device;
        Mapping? mapping;
        lock (_gate)
        {
            if (_isClosed) return;
            _isClosed = true;
            (device, mapping) = (_device, _mapping);
        }
        _patience.Dispose();
        _renewal?.Dispose();
        try
        {
            NatUtility.DeviceFound -= Found;
            NatUtility.StopDiscovery();
            // Tidy up at the router, but do not let a silent one hold up the end of the match.
            if (device is not null && mapping is not null) device.DeletePortMapAsync(mapping).Wait(TimeSpan.FromSeconds(1));
        }
        catch (Exception)
        {
            // The lease runs out by itself.
        }
    }

    private void GiveUp()
    {
        lock (_gate)
        {
            if (_state == RouterState.Searching) _state = RouterState.NotFound;
        }
    }

    private async void Found(object? sender, DeviceEventArgs found)
    {
        try
        {
            await Ask(found.Device);
        }
        catch (Exception)
        {
            // Routers answer in many broken ways. None of them may end the game.
            lock (_gate)
            {
                if (_state is RouterState.Searching or RouterState.NotFound) _state = RouterState.Refused;
            }
        }
    }

    private async Task Ask(INatDevice device)
    {
        lock (_gate)
        {
            // A router often answers over UPnP and NAT-PMP at once. One open port is enough.
            if (_isClosed || _state == RouterState.Open) return;
        }

        IPAddress? address = null;
        try
        {
            address = await device.GetExternalIPAsync();
        }
        catch (Exception)
        {
            // Some routers open ports but keep their address to themselves.
        }
        if (address is not null)
        {
            lock (_gate)
            {
                _address ??= address;
                // The router sits behind another one that it cannot open. A port here would lead nowhere.
                if (Addresses.ReachOf(address) != Reach.Internet)
                {
                    if (_state != RouterState.Open) _state = RouterState.SharedAddress;
                    return;
                }
            }
        }

        Mapping mapping;
        try
        {
            mapping = await device.CreatePortMapAsync(new Mapping(Mono.Nat.Protocol.Udp, _port, _port, LeaseSeconds, Name));
        }
        catch (MappingException)
        {
            // Some routers only know ports that stay open until they are closed again.
            mapping = await device.CreatePortMapAsync(new Mapping(Mono.Nat.Protocol.Udp, _port, _port, 0, Name));
        }

        lock (_gate)
        {
            if (!_isClosed && _state != RouterState.Open)
            {
                (_device, _mapping, _publicPort) = (device, mapping, mapping.PublicPort);
                if (address is not null) _address = address;
                _state = RouterState.Open;
                if (mapping.Lifetime > 0)
                    _renewal = new Timer(_ => Renew(), null, TimeSpan.FromSeconds(mapping.Lifetime / 2.0), TimeSpan.FromSeconds(mapping.Lifetime / 2.0));
                return;
            }
        }
        // Somebody else was faster, or the match is over: this one is not needed.
        await device.DeletePortMapAsync(mapping);
    }

    private async void Renew()
    {
        INatDevice? device;
        Mapping? mapping;
        lock (_gate)
        {
            if (_isClosed) return;
            (device, mapping) = (_device, _mapping);
        }
        try
        {
            if (device is not null && mapping is not null) await device.CreatePortMapAsync(mapping);
        }
        catch (Exception)
        {
            // The match goes on over the connection it has. Only a new player would notice.
        }
    }
}
