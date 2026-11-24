#if UNITY_EDITOR
using DemiMod.ModioIntegration;
using UnityEditor;

/// <summary>
/// Keeps the old "Mod.io Login" menu item working. It opens the combined sign-in and upload window.
/// </summary>
public static class ModIODemiMod
{
    [MenuItem("Project Demigod/Mod.io Login")]
    public static void ShowModIOLogin() => DemiModioUploadWindow.ShowWindow();
}
#endif
