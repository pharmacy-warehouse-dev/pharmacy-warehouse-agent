using PharmacyWarehouse.Agent.Application.Discovery;
using PharmacyWarehouse.Agent.Application.Discovery.Mailbox;

namespace PharmacyWarehouse.Setup.WinForms.Forms;

/// <summary>
/// Wizard page: "What is the Agent allowed to do in this database?"
/// The Agent service asks the database (it never writes any data), and this page shows the answer.
/// DialogResult.OK    = user accepted it (see Result).
/// DialogResult.Retry = user wants to choose another database.
/// </summary>
public sealed class PermissionCheckForm : Form
{
    private readonly DiscoveryClient _client;
    private readonly DatabaseSelection _selection;
    private readonly CancellationTokenSource _cts = new();

    private readonly Label _summary = new() { AutoSize = true, MaximumSize = new Size(560, 0) };
    private readonly Label _level = new() { AutoSize = true, Font = new Font(SystemFonts.DefaultFont.FontFamily, 14, FontStyle.Bold) };
    private readonly Label _message = new() { AutoSize = true, MaximumSize = new Size(560, 0) };
    private readonly ListView _facts = new() { View = View.Details, Width = 560, Height = 150, FullRowSelect = true, Visible = false };

    private readonly Button _recheck = new() { Text = "Check again", AutoSize = true };
    private readonly Button _back = new() { Text = "Choose another database", AutoSize = true };
    private readonly Button _use = new() { Text = "Use this database", AutoSize = true, Enabled = false };

    private PermissionCheckResult? _last;

    /// <summary>Set when the user presses "Use this database".</summary>
    public VerifiedSelection? Result { get; private set; }

    public PermissionCheckForm(DiscoveryClient client, DatabaseSelection selection)
    {
        _client = client;
        _selection = selection;

        Text = "Warehouse Agent - Check permissions";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(600, 420);
        Padding = new Padding(16);

        _facts.Columns.Add("Permission", 400);
        _facts.Columns.Add("Allowed", 120);

        _summary.Text = Describe(selection);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
        buttons.Controls.AddRange(new Control[] { _recheck, _back, _use });

        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true
        };
        layout.Controls.AddRange(new Control[] { _summary, _level, _message, _facts, buttons });
        Controls.Add(layout);

        Shown += async (_, _) => await CheckAsync();
        FormClosing += (_, _) => _cts.Cancel();

        _recheck.Click += async (_, _) => await CheckAsync();
        _back.Click += (_, _) => { DialogResult = DialogResult.Retry; Close(); };
        _use.Click += (_, _) => OnUse();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _cts.Dispose();
        base.Dispose(disposing);
    }

    private static string Describe(DatabaseSelection s)
    {
        var what = s.Provider == DatabaseProvider.Access
            ? $"Access file: {s.Location}"
            : $"{s.Provider} server {s.Location}, database '{s.DatabaseName}'";
        return what + (s.Credentials?.Username is { Length: > 0 } user ? $", login '{user}'" : "");
    }

    private async Task CheckAsync()
    {
        SetBusy(true);
        _last = null;
        _use.Enabled = false;
        _facts.Visible = false;
        _facts.Items.Clear();
        _level.Text = "";
        SetMessage("Checking what the Agent is allowed to do... (nothing is changed in your data)", Color.Black);

        try
        {
            var response = await _client.CheckPermissionsAsync(_selection, _cts.Token);

            if (!response.Succeeded || response.Value is null)
            {
                SetMessage(response.Message ?? "The check failed.", Color.Firebrick);
                return;
            }

            ShowResult(response.Value);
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

    private void ShowResult(PermissionCheckResult result)
    {
        _last = result;

        if (!result.WasChecked)
        {
            _level.ForeColor = Color.Firebrick;
            _level.Text = result.Outcome switch
            {
                PermissionOutcome.InvalidCredentials => "Login rejected",
                PermissionOutcome.AccessDenied => "Access denied",
                PermissionOutcome.ServerUnreachable => "Server not reachable",
                PermissionOutcome.DatabaseNotFound or PermissionOutcome.FileNotFound => "Not found",
                PermissionOutcome.TimedOut => "Timed out",
                _ => "Check failed"
            };
            SetMessage(result.Message ?? "The check failed.", Color.Firebrick);
            return;
        }

        foreach (var fact in result.Facts)
        {
            var item = new ListViewItem(new[] { fact.Name, fact.Granted ? "Yes" : "No" })
            {
                ForeColor = fact.Granted ? Color.SeaGreen : Color.Firebrick
            };
            _facts.Items.Add(item);
        }
        _facts.Visible = true;

        switch (result.Level)
        {
            case AccessLevel.ReadWrite:
                _level.ForeColor = Color.SeaGreen;
                _level.Text = "Read and write";
                break;
            case AccessLevel.ReadOnly:
                _level.ForeColor = Color.DarkOrange;
                _level.Text = "Read only";
                break;
            default:
                _level.ForeColor = Color.Firebrick;
                _level.Text = "No access";
                break;
        }

        SetMessage(result.Message ?? "", Color.Black);
        _use.Enabled = result.Level != AccessLevel.None;
    }

    private void OnUse()
    {
        if (_last is null || !_last.WasChecked || _last.Level == AccessLevel.None) return;

        if (_last.Level == AccessLevel.ReadOnly)
        {
            var answer = MessageBox.Show(this,
                "The Agent will only be able to READ this database. It will not be able to write changes to it.\n\nUse it anyway?",
                "Read-only access", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes) return;
        }

        Result = new VerifiedSelection(_selection, _last.Level, DateTimeOffset.UtcNow);
        DialogResult = DialogResult.OK;
        Close();
    }

    private void SetBusy(bool busy)
    {
        _recheck.Enabled = !busy;
        _back.Enabled = !busy;
        UseWaitCursor = busy;
    }

    private void SetMessage(string text, Color color)
    {
        _message.ForeColor = color;
        _message.Text = text;
    }
}
