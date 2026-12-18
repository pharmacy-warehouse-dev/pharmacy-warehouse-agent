using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmacyWarehouse.Agent.Infrastructure.Persistence;

public static class AgentPaths
{
    public static string StateDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "PharmacyWarehouse", "Agent", "state");

    public static string DatabaseFile => Path.Combine(StateDirectory, "agent.db");
}