using System;

/// <summary>
/// One baked hand pose stored on the <see cref="PlayerAvatar"/>, with left and right finger data for a named game slot.
/// Field names must match the game's copy.
/// </summary>
[Serializable]
public class AvatarHandPoseEntry
{
    /// <summary>Game pose-slot name, e.g. "relaxed", "closedFist", "pistol". Order matches the bake list.</summary>
    public string slot;

    public HVRHandPoseData leftHand;
    public HVRHandPoseData rightHand;
}
