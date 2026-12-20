using PharmacyWarehouse.Agent.Application.Auth;
using PharmacyWarehouse.Agent.Application.Discovery.Mailbox;

namespace PharmacyWarehouse.Setup.WinForms.Forms;

public sealed class LoginForm : Form
{
    private readonly LoginService _login;
    private readonly DiscoveryClient _discovery;

    private readonly TextBox _email = new() { Width = 320 };
    private readonly TextBox _password = new() { Width = 320, UseSystemPasswordChar = true };
    private readonly Button _signIn = new() { Text = "Sign in", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(320, 0) };

    public LoginForm(LoginService login, DiscoveryClient discovery)
    {
        _login = login;
        _discovery = discovery;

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

                // Next wizard page: Database Discovery.
                Hide();
                using var discoveryPage = new DatabaseDiscoveryForm(_discovery);
                if (discoveryPage.ShowDialog() == DialogResult.OK && discoveryPage.Selection is { } selection)
                {
                    // Next step (Permission Check) will receive 'selection'. For now just show it.
                    MessageBox.Show(
                        $"Selected: {selection.Provider} - {selection.Location}" +
                        (selection.DatabaseName is null ? "" : $" / {selection.DatabaseName}"),
                        "Database selected", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    Close();
                }
                else
                {
                    Show(); // user closed the page without choosing: back to the sign-in screen
                }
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
}
