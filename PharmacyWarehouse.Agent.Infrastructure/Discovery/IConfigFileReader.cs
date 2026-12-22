using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

public interface IConfigFileReader
{
    /// <summary>Returns the file text, or null if it can't be read. The port is only a hint, so this never throws.</summary>
    string? TryReadAllText(string path);
}
