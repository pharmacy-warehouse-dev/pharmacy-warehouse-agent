using PharmacyWarehouse.Agent.Application.Discovery;
using PharmacyWarehouse.Agent.Application.Discovery.Mailbox;

namespace PharmacyWarehouse.Setup.WinForms.Forms;

/// <summary>
/// Wizard page: find databases on this machine, let the user pick one.
/// Step 1: Scan (servers and Access files).  Step 2: for SQL Server / MySQL, sign in and pick a database.
/// The real work is done by the Agent service (through DiscoveryClient); this form only shows results.
/// </summary>
public sealed class DatabaseDiscoveryForm : Form
{
    private readonly DiscoveryClient _client;
    private readonly CancellationTokenSource _cts = new();

    private readonly Button _scan = new() { Text = "Scan again", AutoSize = true };
    private readonly Button _browse = new() { Text = "Browse for an Access file...", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(700, 0) };
    private readonly Label _warnings = new() { AutoSize = true, MaximumSize = new Size(700, 0), ForeColor = Color.DarkOrange };

    private readonly ListView _servers = new()
    {
        View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, Width = 700, Height = 170
    };

    private readonly GroupBox _loginBox = new() { Text = "Sign in to the server", Width = 700, Height = 120, Visible = false };
    private readonly ComboBox _authMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly TextBox _username = new() { Width = 200 };
    private readonly TextBox _password = new() { Width = 200, UseSystemPasswordChar = true };
    private readonly Button _connect = new() { Text = "Connect", AutoSize = true };

    private readonly Label _databasesLabel = new() { Text = "Databases on this server:", AutoSize = true, Visible = false };
    private readonly ListBox _databases = new() { Width = 700, Height = 110, Visible = false };

    private readonly Button _continue = new() { Text = "Continue", AutoSize = true, Enabled = false };

    private readonly List<DiscoveryCandidate> _candidates = new();
    private DiscoveryCandidate? _selectedServer;
    private DatabaseCredentials? _usedCredentials;

    /// <summary>Set when the user presses Continue (DialogResult.OK).</summary>
    public DatabaseSelection? Selection { get; private set; }

    public DatabaseDiscoveryForm(DiscoveryClient client)
    {
        _client = client;

        Text = "Warehouse Agent - Choose your database";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(740, 620);
        Padding = new Padding(16);

        _servers.Columns.Add("Type", 90);
        _servers.Columns.Add("Name", 220);
        _servers.Columns.Add("Location", 290);
        _servers.Columns.Add("State", 80);

        BuildLoginBox();

        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true
        };

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
        buttons.Controls.AddRange(new Control[] { _scan, _browse });

        layout.Controls.AddRange(new Control[]
        {
            new Label { Text = "Databases found on this computer:", AutoSize = true },
            _servers, buttons, _status, _warnings,
            _loginBox, _databasesLabel, _databases, _continue
        });
        Controls.Add(layout);

        Shown += async (_, _) => await ScanAsync();
        FormClosing += (_, _) =>
        {
            _cts.Cancel();       // stop waiting for the Agent; the client withdraws any pending request
            _password.Clear();   // never keep the password in the UI
        };

        _scan.Click += async (_, _) => await ScanAsync();
        _browse.Click += (_, _) => BrowseForAccessFile();
        _servers.SelectedIndexChanged += (_, _) => OnServerSelected();
        _connect.Click += async (_, _) => await ConnectAsync();
        _databases.SelectedIndexChanged += (_, _) => _continue.Enabled = _databases.SelectedItem is not null;
        _continue.Click += (_, _) => OnContinue();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _cts.Dispose();
        base.Dispose(disposing);
    }

    private void BuildLoginBox()
    {
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2, Padding = new Padding(8) };
        grid.Controls.Add(new Label { Text = "Sign in with", AutoSize = true }, 0, 0);
        grid.Controls.Add(_authMode, 1, 0);
        grid.Controls.Add(new Label { Text = "Username", AutoSize = true }, 0, 1);
        grid.Controls.Add(_username, 1, 1);
        grid.Controls.Add(new Label { Text = "Password", AutoSize = true }, 2, 1);
        grid.Controls.Add(_password, 3, 1);
        grid.Controls.Add(_connect, 3, 0);
        _loginBox.Controls.Add(grid);

        _authMode.SelectedIndexChanged += (_, _) =>
        {
            var windows = _authMode.SelectedIndex == 1;
            _username.Enabled = !windows;
            _password.Enabled = !windows;
        };
    }

    // ---------- Step 1: scan ----------

    private async Task ScanAsync()
    {
        SetBusy(true);
        ResetSelection();
        _warnings.Text = "";
        SetStatus("Scanning this computer... (this can take up to 30 seconds)", Color.Black);

        try
        {
            var response = await _client.ScanAsync(_cts.Token);

            if (!response.Succeeded || response.Value is null)
            {
                SetStatus(response.Message ?? "The scan failed.", Color.Firebrick);
                return;
            }

            ShowScanResult(response.Value);
        }
        catch (OperationCanceledException)
        {
            // form closed: nothing to show
        }
        finally
        {
            if (!IsDisposed) SetBusy(false);
        }
    }

    private void ShowScanResult(ScanResult scan)
    {
        if (scan.Status == ScanStatus.Failed)
        {
            SetStatus(scan.SystemError ?? "Every provider failed. See the details below, or browse for an Access file.", Color.Firebrick);
            ShowWarnings(scan);
            return;
        }

        _candidates.Clear();
        _candidates.AddRange(scan.Candidates);
        RefreshServerList();
        ShowWarnings(scan);

        if (_candidates.Count == 0)
            SetStatus("No databases were found automatically. Use \"Browse\" to pick an Access file.", Color.Black);
        else
            SetStatus($"Found {_candidates.Count} database source(s). Select one.", Color.SeaGreen);
    }

    private void ShowWarnings(ScanResult scan)
    {
        var lines = scan.Providers
            .Where(p => !p.IsSuccess)
            .Select(p => $"Warning: {p.Provider} discovery {(p.Outcome == ProviderOutcome.TimedOut ? "timed out" : "failed")} - {p.ErrorMessage}")
            .ToList();

        if (lines.Count > 0) lines.Add("The other results are still valid. You can continue, or press \"Scan again\" to retry.");
        _warnings.Text = string.Join(Environment.NewLine, lines);
    }

    private void RefreshServerList()
    {
        _servers.Items.Clear();
        foreach (var c in _candidates)
        {
            var item = new ListViewItem(new[] { c.Provider.ToString(), c.DisplayName, c.Location, c.State.ToString() }) { Tag = c };
            _servers.Items.Add(item);
        }
    }

    private void BrowseForAccessFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Select your Access database",
            Filter = "Access databases (*.accdb;*.mdb)|*.accdb;*.mdb"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var candidate = new DiscoveryCandidate(
            DatabaseProvider.Access, Path.GetFileName(dialog.FileName), dialog.FileName,
            CandidateState.FileFound, CredentialRequirement.Unknown);

        if (_candidates.All(c => c.Key != candidate.Key))
        {
            _candidates.Add(candidate);
            RefreshServerList();
        }

        foreach (ListViewItem item in _servers.Items)
            if (item.Tag is DiscoveryCandidate c && c.Key == candidate.Key)
            {
                item.Selected = true;
                item.EnsureVisible();
            }
    }

    // ---------- Step 2: pick a server, sign in, pick a database ----------

    private void OnServerSelected()
    {
        ResetSelection();
        if (_servers.SelectedItems.Count == 0 || _servers.SelectedItems[0].Tag is not DiscoveryCandidate candidate) return;

        _selectedServer = candidate;

        if (candidate.Provider == DatabaseProvider.Access)
        {
            // The file IS the database: nothing to sign in to or list.
            _continue.Enabled = true;
            SetStatus("Access file selected. Press Continue.", Color.SeaGreen);
            return;
        }

        _authMode.Items.Clear();
        _authMode.Items.Add("Username and password");
        if (candidate.Provider == DatabaseProvider.SqlServer) _authMode.Items.Add("Windows Authentication");
        _authMode.SelectedIndex = 0;
        _loginBox.Visible = true;

        SetStatus(candidate.State == CandidateState.Stopped
            ? "This server's service is stopped. Start it, then press Connect."
            : "Enter the server's username and password, then press Connect.", candidate.State == CandidateState.Stopped ? Color.DarkOrange : Color.Black);
    }

    private async Task ConnectAsync()
    {
        if (_selectedServer is null) return;

        var credentials = _authMode.SelectedIndex == 1
            ? DatabaseCredentials.Windows()
            : DatabaseCredentials.UserPassword(_username.Text.Trim(), _password.Text);

        SetBusy(true);
        _databases.Items.Clear();
        _continue.Enabled = false;
        SetStatus("Connecting...", Color.Black);

        try
        {
            var response = await _client.ListDatabasesAsync(
                new ListDatabasesRequest(_selectedServer.Provider, _selectedServer.Location, credentials), _cts.Token);

            if (!response.Succeeded || response.Value is null)
            {
                SetStatus(response.Message ?? "Could not connect.", Color.Firebrick);
                return;
            }

            var result = response.Value;
            if (!result.IsSuccess)
            {
                SetStatus(result.Message ?? "Could not list the databases.", Color.Firebrick);
                return;
            }

            _usedCredentials = credentials;
            _databasesLabel.Visible = true;
            _databases.Visible = true;
            foreach (var name in result.Databases) _databases.Items.Add(name);

            SetStatus(result.Databases.Count == 0
                    ? "Connected, but this login can't see any user databases. Try another login."
                    : "Connected. Select the pharmacy database.",
                result.Databases.Count == 0 ? Color.DarkOrange : Color.SeaGreen);
        }
        catch (OperationCanceledException)
        {
            // form closed
        }
        finally
        {
            if (!IsDisposed) SetBusy(false);
        }
    }

    private void OnContinue()
    {
        if (_selectedServer is null) return;

        var isAccess = _selectedServer.Provider == DatabaseProvider.Access;
        var databaseName = isAccess ? null : _databases.SelectedItem as string;
        if (!isAccess && databaseName is null) return;

        Selection = new DatabaseSelection(
            _selectedServer.Provider,
            _selectedServer.Location,
            databaseName,
            isAccess ? null : _usedCredentials);

        DialogResult = DialogResult.OK;
        Close();
    }

    // ---------- helpers ----------

    private void ResetSelection()
    {
        _selectedServer = null;
        _usedCredentials = null;
        _loginBox.Visible = false;
        _databasesLabel.Visible = false;
        _databases.Visible = false;
        _databases.Items.Clear();
        _continue.Enabled = false;
    }

    private void SetBusy(bool busy)
    {
        _scan.Enabled = !busy;
        _browse.Enabled = !busy;
        _connect.Enabled = !busy;
        UseWaitCursor = busy;
    }

    private void SetStatus(string text, Color color)
    {
        _status.ForeColor = color;
        _status.Text = text;
    }
}
