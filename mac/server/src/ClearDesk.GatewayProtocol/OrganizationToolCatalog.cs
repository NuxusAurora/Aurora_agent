namespace ClearDesk.GatewayProtocol;

public static partial class NativeToolCatalog
{
    private static readonly Tool[] OrganizationCatalog =
    [
        new("read_recent_apps", "Read the current user's actual recorded application launches, newest first, deduplicated and still launchable, up to eight, plus the current Aurora dock IDs/names/enabled state. Returns names, opaque IDs and observed system order (timestamps may be absent), never executable paths. Empty/partial history is valid; never invent eight apps. Requires confirmation and creates request-local candidates. Re-observe this after an interrupted dock operation.", []),
        new("pin_recent_apps", "Pin up to count (1..8) candidates from read_recent_apps to Aurora's dock in observed order, replacing the displayed dock list. No arbitrary IDs or paths. Explicit confirmation shows the actual launch targets. Returns verified saved count/names; missing history fails. Appearance is light/dark. Does not move desktop files.", [Number("count", 1, 8, true), new("appearance", "string", true, 20, Choices: ["light", "dark"])]),
        new("read_taskbar_state", "Read back the real macOS Dock auto-hide state after confirmation. Use to re-observe an interrupted taskbar operation.", []),
        new("set_taskbar_autohide", "Set macOS Dock auto-hide to explicit enabled boolean after confirmation, preserving other Dock preferences. Read back before reporting success; cancellation or failed verification attempts to restore the original setting. Independent of widget undo.", [new("enabled", "boolean")])
    ];
    public static bool IsOrganization(string name) => OrganizationCatalog.Any(tool => tool.Name == name);
}
