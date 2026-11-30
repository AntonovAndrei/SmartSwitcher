namespace SmartSwitcher.Core.Models;

public enum KeyboardLayout
{
    Unknown = 0,
    English = 1,
    Russian = 2
}

public enum SwitchActionType
{
    AutoSwitch,
    ManualSwitch,
    Undo,
    SelectionConvert,
    TypoFix,
    YoFix,
    SmartTrick,
    PasswordEnForce,
    PauseToggled,
    CapsLockFix,
    CaseConvert
}

public enum SoundPreset
{
    SoftClick = 0,
    Typewriter = 1,
    Drop = 2
}
