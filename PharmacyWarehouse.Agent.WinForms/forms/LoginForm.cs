using PharmacyWarehouse.Agent.Application.Auth;
using PharmacyWarehouse.Agent.Application.Discovery;
using PharmacyWarehouse.Agent.Application.Discovery.Mailbox;
using PharmacyWarehouse.Agent.Application.Schema;

namespace PharmacyWarehouse.Setup.WinForms.Forms;

public sealed class LoginForm : Form
{
    private readonly LoginService _login;
    private readonly DiscoveryClient _discovery;
    private readonly IDatabaseSelectionStore _selections;
    private readonly ISchemaSyncStore _syncStore;

    private readonly TextBox _email = new() { Width = 320 };
    private readonly TextBox _password = new() { Width = 320, UseSystemPasswordChar = true };
    private readonly Button _signIn = new() { Text = "Sign in", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(320, 0) };

    public LoginForm(LoginService login, DiscoveryClient discovery, IDatabaseSelectionStore selections, ISchemaSyncStore syncStore)
    {
        _login = login;
        _discovery = discovery;
        _selections = selections;
        _syncStore = syncStore;

        Text = "Warehouse Agent - Sign in";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);

        var layout = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            AutoSize = true,
            WrapContents = false
        };
        layout.Controls.AddRange(new Control[]
        {
            new Label { Text = "Email", AutoSize = true }, _email,
            new Label { Text = "Password", AutoSize = true }, _password,
            _signIn, _status
        });
        Controls.Add(layout);

        AcceptButton = _signIn;
        _signIn.Click += async (_, _) => await OnSignInAsync();
    }

    private async Task OnSignInAsync()
    {
        _signIn.Enabled = false;
        _status.ForeColor = SystemColors.ControlText;
        _status.Text = "Signing in...";

        try
        {
            var result = await _login.LoginAsync(_email.Text, _password.Text, CancellationToken.None);

            _status.ForeColor = result.Succeeded ? Color.SeaGreen : Color.Firebrick;
            _status.Text = result.Message;

            if (result.Succeeded)
            {
                _password.Clear(); // never keep the password in the UI

                Hide();
                await RunDatabaseStepsAsync();
            }
        }
        catch (Exception ex)
        {
            _status.ForeColor = Color.Firebrick;
            _status.Text = "Unexpected error: " + ex.Message;
        }
        finally
        {
            _signIn.Enabled = true;
        }
    }

    /// <summary>Wizard pages after sign-in: choose a database, check what the Agent may do there, save the choice.</summary>
    private async Task RunDatabaseStepsAsync()
    {
        while (true)
        {
            using var discoveryPage = new DatabaseDiscoveryForm(_discovery);
            if (discoveryPage.ShowDialog() != DialogResult.OK || discoveryPage.Selection is not { } selection)
            {
                Show(); // user closed the page without choosing: back to the sign-in screen
                return;
            }

            using var permissionPage = new PermissionCheckForm(_discovery, selection);
            var answer = permissionPage.ShowDialog();

            if (answer == DialogResult.Retry) continue; // "Choose another database"

            if (answer == DialogResult.OK && permissionPage.Result is { } verified)
            {
                await _selections.SaveAsync(verified, CancellationToken.None);

                if (verified.Level == AccessLevel.ReadWrite)
                {
                    await _syncStore.MarkPendingAsync(CancellationToken.None);
                }

                MessageBox.Show(
                    $"Saved: {verified.Selection.Provider} - {verified.Selection.Location}" +
                    (verified.Selection.DatabaseName is null ? "" : $" / {verified.Selection.DatabaseName}") +
                    $"\nAccess: {verified.Level}",
                    "Database saved", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close(); // next wizard page (install/start the service) goes here
                return;
            }

            Show();
            return;
        }
    }
}
