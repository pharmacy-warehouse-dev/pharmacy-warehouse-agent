using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmacyWarehouse.Agent.Application.Auth;

/// <param name="WarehouseAccountType">UserType value (name or number) that means "warehouse".</param>
/// <param name="RequiredApprovalStatus">ApprovalState value (name or number) the account must have. Null or empty = not checked.</param>
public sealed record LoginPolicy(string WarehouseAccountType, string? RequiredApprovalStatus = null);