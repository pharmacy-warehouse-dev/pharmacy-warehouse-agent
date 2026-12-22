using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using PharmacyWarehouse.Agent.Application.Discovery;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

public sealed class MySqlDiscoverer : IServerDiscoverer
{
    public const int DefaultPort = 3306;

    private readonly IMySqlServiceSource _source;
    private readonly IConfigFileReader _config;

    public MySqlDiscoverer(IMySqlServiceSource source, IConfigFileReader config)
    {
        _source = source;
        _config = config;
    }

    public DatabaseProvider Provider => DatabaseProvider.MySql;

    public Task<IReadOnlyList<DiscoveryCandidate>> DiscoverAsync(CancellationToken ct)
    {
        var candidates = new List<DiscoveryCandidate>();

        foreach (var service in _source.GetServices(ct))
        {
            ct.ThrowIfCancellationRequested();

            var commandLine = MySqlServiceCommandLine.Parse(service.ImagePath);
            if (commandLine is null) continue; // looked like MySQL by name or path, but it's not a server

            var location = $"localhost:{ResolvePort(commandLine)}";

            candidates.Add(new DiscoveryCandidate(
                DatabaseProvider.MySql,
                DisplayName: $"{service.ServiceName} ({location})",
                Location: location,
                State: service.State,
                Credentials: CredentialRequirement.Unknown));
        }

        return Task.FromResult<IReadOnlyList<DiscoveryCandidate>>(candidates);
    }

    /// <summary>Same priority MySQL uses: command line, then config file, then the default.</summary>
    private int ResolvePort(MySqlCommandLine commandLine)
    {
        if (commandLine.Port is { } fromArgs) return fromArgs;

        if (commandLine.DefaultsFile is { } file)
        {
            var text = _config.TryReadAllText(file);
            if (text is not null && MyIniParser.ReadMysqldPort(text) is { } fromConfig)
                return fromConfig;
        }

        return DefaultPort;
    }
}