using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using SortArmouryChest.Sorting;
using SortArmouryChest.Windows;

namespace SortArmouryChest;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/sortarmoury";

    public Configuration Configuration { get; }
    public JunkFinder Finder { get; }
    public MoveQueue Mover { get; }

    public readonly WindowSystem WindowSystem = new("SortArmouryChest");
    public MainWindow MainWindow { get; }
    public ConfigWindow ConfigWindow { get; }

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Finder = new JunkFinder(Configuration);
        Mover = new MoveQueue();
        Mover.StoreCompleted += moved =>
        {
            if (Configuration.SortAfterMove && moved > 0) ArmourySort.Run();
        };

        MainWindow = new MainWindow(this);
        ConfigWindow = new ConfigWindow(this);
        WindowSystem.AddWindow(MainWindow);
        WindowSystem.AddWindow(ConfigWindow);

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open Sort Armoury Chest. '/sortarmoury config' opens settings.",
        });

        PluginInterface.UiBuilder.Draw += WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += OpenMain;
        PluginInterface.UiBuilder.OpenConfigUi += ConfigWindow.Toggle;
        Framework.Update += Mover.OnUpdate;
    }

    public void Dispose()
    {
        Framework.Update -= Mover.OnUpdate;
        PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= OpenMain;
        PluginInterface.UiBuilder.OpenConfigUi -= ConfigWindow.Toggle;
        WindowSystem.RemoveAllWindows();
        CommandManager.RemoveHandler(CommandName);
        Mover.Abort("plugin unloaded");
    }

    private void OnCommand(string command, string args)
    {
        if (args.Trim().Equals("config", System.StringComparison.OrdinalIgnoreCase))
            ConfigWindow.Toggle();
        else
            MainWindow.Toggle();
    }

    private void OpenMain()
    {
        MainWindow.Refresh();
        MainWindow.IsOpen = true;
    }
}
