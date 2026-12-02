using CommunityToolkit.Mvvm.DependencyInjection;
using PhoenixReadCopilot.Contracts.Services;
using WinUIEx;

namespace PhoenixReadCopilot.Windows;

public sealed partial class UpdateWindow : WindowEx
{
    private readonly IWindowService _windowService =
        Ioc.Default.GetRequiredService<IWindowService>();

    public UpdateWindow()
    {
        InitializeComponent();
        IsMaximizable = false;
        IsMinimizable = false;
        IsResizable = false;

        Width = 720;
        Height = 460;

        Title = Strings.Resources.AppName;

        this.CenterOnScreen();
        AppWindow.SetIcon("Assets/Logo/Icon.ico");
        SetTitleBar(TitleBar);
        _windowService.RegisterWindow(this);
    }
}
