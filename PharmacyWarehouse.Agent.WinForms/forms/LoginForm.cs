using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using PharmacyWarehouse.Agent.Application.Auth;

namespace PharmacyWarehouse.Setup.WinForms.Forms;

public sealed class LoginForm : Form
{
    private readonly LoginService _login;

    private readonly TextBox _email = new() { Width = 320 };
    private readonly TextBox _password = new() { Width = 320, UseSystemPasswordChar = true };
    private readonly Button _signIn = new() { Text = "Sign in", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(320, 0) };

    public LoginForm(LoginService login)
    {
        _login = login;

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
                // Next wizard page goes here (for now the form stays open so you can see the result).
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