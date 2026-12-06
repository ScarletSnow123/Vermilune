using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Vermilune.Core;

namespace Vermilune.Avalonia.Views;

public partial class MultiplayerPage : UserControl
{
    public MultiplayerPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Load();
    }

    private void Load()
    {
        var settings = LauncherApp.I.Settings;
        RoomBox.Text = settings.MultiplayerRoom;
        IpBox.Text = settings.MultiplayerIp;
        PortBox.Text = settings.ServerPort.ToString();
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        var settings = LauncherApp.I.Settings;
        settings.MultiplayerRoom = RoomBox.Text ?? "";
        if (!string.IsNullOrWhiteSpace(IpBox.Text)) settings.MultiplayerIp = IpBox.Text!.Trim();
        if (int.TryParse(PortBox.Text, out var port) && port is > 0 and < 65536) settings.ServerPort = port;
        LauncherApp.I.Save();
        StatusText.Text = "存好了。";
    }
}
