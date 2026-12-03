using UnityEngine;

/// <summary>
/// Marks an object the game makes grabbable when the mod loads. Keep the class name and fields as they are, so
/// a mod built with it keeps its settings.
/// </summary>
public class HVRGrabbablePlaceHolder : MonoBehaviour
{
    public bool Stationary;

    public HVRGrabbable Grabbable;
}
