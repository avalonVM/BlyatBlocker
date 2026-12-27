using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace CS2RegionPicker;

// Only called when the user explicitly changes the sign-in option.
internal static class LoginTask
{
    static dynamic Connect()
    {
        dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
        scheduler.Connect();
        return scheduler;
    }

    static string TaskName(WindowsIdentity user) => "BlyatBlocker-" + user.User!.Value;

    public static bool Enabled()
    {
        using var user = WindowsIdentity.GetCurrent();
        dynamic root = Connect().GetFolder(@"\");
        try
        {
            dynamic item = root.GetTask(TaskName(user));
            return item.Enabled && string.Equals((string)item.Definition.Actions.Item(1).Path,
                Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is FileNotFoundException || ex.HResult == unchecked((int)0x80070002))
        { return false; }
    }

    public static void Set(bool enabled)
    {
        using var user = WindowsIdentity.GetCurrent();
        string name = TaskName(user);
        dynamic scheduler = Connect();
        dynamic folder = scheduler.GetFolder(@"\");
        if (!enabled) { folder.DeleteTask(name, 0); return; }
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException();
        if (!string.Equals(Path.GetFileName(exe), "BlyatBlocker.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(exe);
        dynamic definition = scheduler.NewTask(0);
        definition.RegistrationInfo.Description = "BlyatBlocker";
        definition.Principal.UserId = user.Name;
        definition.Principal.LogonType = 3; // interactive token
        definition.Principal.RunLevel = 1; // existing administrator manifest
        definition.Settings.ExecutionTimeLimit = "PT0S";
        definition.Settings.DisallowStartIfOnBatteries = false;
        definition.Settings.StopIfGoingOnBatteries = false;
        dynamic trigger = definition.Triggers.Create(9);
        trigger.UserId = user.Name;
        dynamic action = definition.Actions.Create(0);
        action.Path = exe;
        action.WorkingDirectory = Path.GetDirectoryName(exe);
        folder.RegisterTaskDefinition(name, definition, 6, user.Name, null, 3, null);
    }
}
