/*
ImageGlass - A Fast, Seamless Photo Viewer
Copyright (C) 2010 - 2027 DUONG DIEU PHAP
Project homepage: https://imageglass.org

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/
using Avalonia.Controls;
using Avalonia.Layout;
using ImageGlass.Common;
using ImageGlass.Common.Localization;
using ImageGlass.Common.MysqlTags;
using ImageGlass.UI;
using ImageGlass.UI.Windowing;
using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace ImageGlass.Tools;

internal sealed class MysqlTagPanelSettingsWindow : DialogWindow
{
    private readonly PhTextBox _txtHost = new();
    private readonly PhTextBox _txtPort = new();
    private readonly PhTextBox _txtDatabase = new();
    private readonly PhTextBox _txtUser = new();
    private readonly PhTextBox _txtPassword = new() { PasswordChar = '•' };
    private readonly PhTextBox _txtSharePrefix = new();
    private readonly PhTextBox _txtMountRoot = new();
    private readonly PhTextBox _txtQueryLimit = new();
    private readonly PhTextBlock _lblStatus = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly PhButton _btnTest = new();
    private readonly MysqlTagPanelConfig _source;


    /// <summary>
    /// Gets a snapshot of the edited config values.
    /// </summary>
    public MysqlTagPanelConfig ResultConfig { get; private set; }


    public MysqlTagPanelSettingsWindow(MysqlTagPanelConfig config)
    {
        _source = config;
        ResultConfig = config;
        IsButton1Visible = true;
        IsButton2Visible = true;
        IsButton3Visible = false;
        DefaultButton = DialogButton.Button1;
        DefaultFocus = DialogFocus.Button1;
        DialogContent = CreateDialogContentElement();
        LoadConfigValues(config);
    }


    protected override int MAX_WIDTH => 520;


    protected override void OnIgLanguageChanged()
    {
        base.OnIgLanguageChanged();

        Title = Core.Lang[LangId.TagPanel_Settings_Title];
        Button1Text = Core.Lang[LangId._OK];
        Button2Text = Core.Lang[LangId._Cancel];
        _btnTest.Text = Core.Lang[LangId.TagPanel_Settings_TestConnection];
    }


    protected override void OnDialogSubmitted(DialogEventArgs e)
    {
        ResultConfig = ReadConfigFromUi();
        base.OnDialogSubmitted(e);
    }


    private void LoadConfigValues(MysqlTagPanelConfig config)
    {
        _txtHost.Text = config.Host;
        _txtPort.Text = config.Port.ToString(CultureInfo.InvariantCulture);
        _txtDatabase.Text = config.Database;
        _txtUser.Text = config.User;
        _txtPassword.Text = config.Password;
        _txtSharePrefix.Text = config.SharePrefix;
        _txtMountRoot.Text = config.MountRoot;
        _txtQueryLimit.Text = config.QueryLimit.ToString(CultureInfo.InvariantCulture);
    }


    private MysqlTagPanelConfig ReadConfigFromUi()
    {
        var result = new MysqlTagPanelConfig();
        result.CopyFrom(_source);
        result.Host = _txtHost.Text?.Trim() ?? string.Empty;
        result.Database = _txtDatabase.Text?.Trim() ?? string.Empty;
        result.User = _txtUser.Text?.Trim() ?? string.Empty;
        result.Password = _txtPassword.Text ?? string.Empty;
        result.SharePrefix = string.IsNullOrWhiteSpace(_txtSharePrefix.Text) ? "Photos" : _txtSharePrefix.Text.Trim();
        result.MountRoot = string.IsNullOrWhiteSpace(_txtMountRoot.Text) ? @"P:\" : _txtMountRoot.Text.Trim();

        if (uint.TryParse(_txtPort.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) && port > 0)
        {
            result.Port = port;
        }

        if (int.TryParse(_txtQueryLimit.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var limit) && limit > 0)
        {
            result.QueryLimit = limit;
        }

        return result;
    }


    private StackPanel CreateDialogContentElement()
    {
        _btnTest.Click += async (_, _) => await TestConnectionAsync();
        _btnTest.HorizontalAlignment = HorizontalAlignment.Left;

        var root = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 8,
            MinWidth = 360,
        };

        root.Children.Add(LabeledField(LangId.TagPanel_Settings_Host, _txtHost));
        root.Children.Add(LabeledField(LangId.TagPanel_Settings_Port, _txtPort));
        root.Children.Add(LabeledField(LangId.TagPanel_Settings_Database, _txtDatabase));
        root.Children.Add(LabeledField(LangId.TagPanel_Settings_User, _txtUser));
        root.Children.Add(LabeledField(LangId.TagPanel_Settings_Password, _txtPassword));
        root.Children.Add(LabeledField(LangId.TagPanel_Settings_SharePrefix, _txtSharePrefix));
        root.Children.Add(LabeledField(LangId.TagPanel_Settings_MountRoot, _txtMountRoot));
        root.Children.Add(LabeledField(LangId.TagPanel_Settings_QueryLimit, _txtQueryLimit));
        root.Children.Add(_btnTest);
        root.Children.Add(_lblStatus);
        return root;
    }


    private static StackPanel LabeledField(LangId label, Control field)
    {
        return new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new PhTextBlock { LangKey = label },
                field,
            },
        };
    }


    private async Task TestConnectionAsync()
    {
        _btnTest.IsEnabled = false;
        _lblStatus.Text = Core.Lang[LangId.TagPanel_Connecting];

        try
        {
            var cfg = ReadConfigFromUi();
            var client = new MysqlTagDbClient(cfg);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var version = await client.TestConnectionAsync(cts.Token).ConfigureAwait(true);
            _lblStatus.Text = Core.Lang[LangId.TagPanel_Settings_TestOk, version];
        }
        catch (Exception ex)
        {
            _lblStatus.Text = Core.Lang[LangId.TagPanel_Settings_TestFailed, ex.Message];
        }
        finally
        {
            _btnTest.IsEnabled = true;
        }
    }
}
