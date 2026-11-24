using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Newtonsoft.Json;
using UnityEngine.UI;
using Formatting = Newtonsoft.Json.Formatting;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Legacy Play Mode tool that records hand poses from the avatar's hands and saves them to a JSON file.
/// The Avatar exporter now bakes hand poses without Play Mode.
/// </summary>
public class HandPoseCopier : MonoBehaviour
{
    public bool debugHandPoseCopier = false;
    
    public PlayerAvatar playerAvatarScript;
    
    private Dictionary<int, bool> PoseCompletedChecklist = new Dictionary<int, bool>();
    int poseCompletedCount = 0;

    public RuntimeAnimatorController avatarRuntimeController;
    public Animator avatarAnimator;
    public List<AnimationClip> handPoseAnimations;
    private AnimationClip currentClipToRecord;
    
    public List<HVRHandPose> handPoses;
    
    public HVRHandPose newPose;
    
    public string jsonFile;

    // IK Targeting Rotation
    public Quaternion rightHandIKRotation;
    public Quaternion leftHandIKRotation;
    
    public Vector3 rightHandIKRotationEuler;
    public Vector3 leftHandIKRotationEuler;

    public int currentPoseIndex = 0;
    public HVRHandPose currentPose;

    // Debug Panel Texts
    public Text currentPoseIndexReadout;
    public Text currentPoseReadout;
    public Text poseCompletionReadout;

    public string avatarModFolderPath;
    
    private void Start()
    {
        for (int i = 0; i < handPoseAnimations.Count; i++)
        {
            PoseCompletedChecklist.Add(i, false);
        }
        
        currentPoseIndex = 0;
        currentClipToRecord = handPoseAnimations[0];
            
        // Play the first animation.
        if (!avatarAnimator)
        {
            Debug.Log("No Avatar Animator Found. Please make sure the Avatar Animator is assigned in the inspector.");
        }
        
        avatarAnimator.Play(currentClipToRecord.name);
        
        if(currentPoseIndexReadout)
            currentPoseIndexReadout.text = "Current Pose Index: " + currentPoseIndex;
        
        if (currentPoseReadout)
            currentPoseReadout.text = "Current Pose: " + currentClipToRecord.name;
        
        if (poseCompletionReadout)
            poseCompletionReadout.text = "Pose Completion: " + "0 / " + handPoseAnimations.Count;
    }


    [ContextMenu("Copy All Hand Poses")]
    public void StartCopyAllHandPoses()
    {
        if (playerAvatarScript && avatarAnimator)
        {
            if(avatarAnimator.runtimeAnimatorController != avatarRuntimeController)
                avatarAnimator.runtimeAnimatorController = avatarRuntimeController;
        }
        
        
        StartCoroutine(CopyAllHandPoses());
    }
    
    public IEnumerator CopyAllHandPoses()
    {
        handPoses = new List<HVRHandPose>();

        for (int i = 0; i < handPoseAnimations.Count; i++)
        {
            currentClipToRecord = handPoseAnimations[i];
            
            // Play the animation.
            avatarAnimator.Play(currentClipToRecord.name);

            yield return new WaitForSeconds(0.25f);

            // Copy the hand poses.
            CreatePoseFromCurrentHandTransform();
            
            yield return new WaitForSeconds(0.25f);
        }
    }



    //[ContextMenu("Create Pose From Current Hand Transform")]
    public void CreatePoseFromCurrentHandTransform()
    {
        if (!playerAvatarScript)
            playerAvatarScript = GetComponent<PlayerAvatar>();
        
        if (playerAvatarScript)
        {
            if (playerAvatarScript.rightHand)
            {
                if(Application.isPlaying)
                    newPose = ScriptableObject.CreateInstance<HVRHandPose>();
                else
                {
                    newPose = new HVRHandPose();
                }

                HVRHandPoseData newRightHandData = new HVRHandPoseData();
                HVRHandPoseData newLeftHandData = new HVRHandPoseData();
                
                newPose.RightHand = newRightHandData;
                newPose.LeftHand = newLeftHandData;

                RecordHandRoots(newPose);
                
                if(currentClipToRecord)
                {
                    newPose.handPoseName = currentClipToRecord.name;
                    newPose.RightHand.handPoseName = currentClipToRecord.name;
                    newPose.LeftHand.handPoseName = currentClipToRecord.name;
                }

                HVRPosableFingerData newFingerData = new HVRPosableFingerData();
                
                // For each finger bone transform. Should be 30 total.
                for (int i = 0; i < playerAvatarScript.fingerBoneTransforms.Count; i++)
                {

                    if (i % 3 == 0)
                    {
                        newFingerData = new HVRPosableFingerData();
                    }

                    if (i < playerAvatarScript.fingerBoneTransforms.Count / 2)
                    {
                        if (i == 0)
                        {
                            newPose.LeftHand.Index = newFingerData;
                        }
                        else if (i == 3)
                        {
                            newPose.LeftHand.Middle = newFingerData;
                        }
                        else if (i == 6)
                        {
                            newPose.LeftHand.Pinky = newFingerData;
                        }
                        else if (i == 9)
                        {
                            newPose.LeftHand.Ring = newFingerData;
                        }
                        else if (i == 12)
                        {
                            newPose.LeftHand.Thumb = newFingerData;
                        }
                        
                    }
                    else
                    {
                        if (i == 15)
                        {
                            newPose.RightHand.Index = newFingerData;
                        }
                        else if (i == 18)
                        {
                            newPose.RightHand.Middle = newFingerData;
                        }
                        else if (i == 21)
                        {
                            newPose.RightHand.Pinky = newFingerData;
                        }
                        else if (i == 24)
                        {
                            newPose.RightHand.Ring = newFingerData;
                        }
                        else if (i == 27)
                        {
                            newPose.RightHand.Thumb = newFingerData;
                        }
                    }
                    
                    Transform currentFinger = playerAvatarScript.fingerBoneTransforms[i];
                        
                    // Get position and rotation from each finger bone transform and store as a new bone data.
                    HVRPosableBoneData newBoneData = new HVRPosableBoneData();
                    newBoneData.Position = currentFinger.localPosition;
                    newBoneData.Rotation = currentFinger.localRotation;
                        
                    // Add the new bone data to the new finger data.
                    newFingerData.Bones.Add(newBoneData);
                }



                // Add the new pose to the hand poses array.
                handPoses.Add(newPose);
                
                if(debugHandPoseCopier)
                    Debug.Log("Added pose " + newPose.name + " to hand poses array.");
            }
        }
    }


    [ContextMenu("Copy Hands for IK Rotation")]
    public void StartCopyHandsForIKRotation()
    {
        if(debugHandPoseCopier)
            Debug.Log("Copied hands for IK rotation.");
        
        rightHandIKRotation = playerAvatarScript.rightHand.transform.rotation;
        leftHandIKRotation = playerAvatarScript.leftHand.transform.rotation;
        
        rightHandIKRotationEuler = playerAvatarScript.rightHand.transform.rotation.eulerAngles;
        leftHandIKRotationEuler = playerAvatarScript.leftHand.transform.rotation.eulerAngles;
    }
    

    public void ConvertHandPosesToJSON()
    {
        AvatarModData avatarModData = new AvatarModData();

        avatarModData.avatarName = playerAvatarScript.name;
        
        avatarModData.avatarHandPoses = handPoses;

        avatarModData.leftHandIKRotation = leftHandIKRotation;
        avatarModData.leftHandIKRotationEuler = leftHandIKRotation.eulerAngles;
        
        if(debugHandPoseCopier)
        {
            Debug.Log("Left Hand IK Rotation: " + leftHandIKRotation);
            Debug.Log("Left Hand IK Rotation: " + leftHandIKRotation.eulerAngles);
        }

        avatarModData.rightHandIKRotation = rightHandIKRotation;
        avatarModData.rightHandIKRotationEuler = rightHandIKRotation.eulerAngles;
        
        if(debugHandPoseCopier)
        {
            Debug.Log("Right Hand IK Rotation: " + rightHandIKRotation);
            Debug.Log("Right Hand IK Rotation: " + rightHandIKRotation.eulerAngles);
        }
        
        jsonFile = JsonConvert.SerializeObject(avatarModData, Formatting.Indented, new JsonSerializerSettings
        {
            ReferenceLoopHandling = ReferenceLoopHandling.Ignore
        });
        
        
        
        // Check if the AvatarModHandPoses.json file exists in Avatar Mod Folder and overwrite it. If not, create one.
        string handPoseCachePath = avatarModFolderPath;
        
        if(debugHandPoseCopier)
            Debug.Log("Writing json file to memory.");
        
        if (File.Exists(handPoseCachePath))
        {
            File.WriteAllText(handPoseCachePath, jsonFile);
            
            if(debugHandPoseCopier)
                Debug.Log("Overwriting existing json file.");
        }
        else
        {
            File.AppendAllText(handPoseCachePath, jsonFile);
            
            if(debugHandPoseCopier)
                Debug.Log("Creating new json file.");
        }
        
        
#if UNITY_EDITOR
        AssetDatabase.Refresh();
#endif
        
        
        Debug.Log("Hand Poses converted to JSON and saved to file! You may now exit Play Mode.");
    }


    public void StartHandPoseProcess()
    {
        if (playerAvatarScript && avatarAnimator)
        {
            if(avatarAnimator.runtimeAnimatorController != avatarRuntimeController)
                avatarAnimator.runtimeAnimatorController = avatarRuntimeController;
        }
        
        handPoses = new List<HVRHandPose>();
        currentPoseIndex = 0;
        currentPose = handPoses[currentPoseIndex];
    }
    
    // Pressed by Canvas Buttons
    
    /// <summary>Stores each hand's local position and rotation as the pose root.</summary>
    public void RecordHandRoots(HVRHandPose handPose)
    {
        handPose.LeftHand.Position = playerAvatarScript.leftHand.localPosition;
        handPose.LeftHand.Rotation = playerAvatarScript.leftHand.localRotation;

        handPose.RightHand.Position = playerAvatarScript.rightHand.localPosition;
        handPose.RightHand.Rotation = playerAvatarScript.rightHand.localRotation;
    }

    [ContextMenu("Confirm Hand Pose")]
    public void ConfirmHandPose()
    {
        // Copy the hand poses.
        CreatePoseFromCurrentHandTransform();
        
        // Update Checklist
        PoseCompletedChecklist[currentPoseIndex] = true;
        
        UpdatePoseCompletionCount();
    }
    
    
    
    public void NextPose()
    {
        if(Application.isPlaying == false)
            return;
        
        currentPoseIndex++;

        if(currentPoseIndex > handPoseAnimations.Count - 1)
            currentPoseIndex = 0;
        
        currentClipToRecord = handPoseAnimations[currentPoseIndex];
            
        // Play the animation.
        avatarAnimator.Play(currentClipToRecord.name);

        if(currentPoseIndexReadout)
            currentPoseIndexReadout.text = "Current Pose Index: " + currentPoseIndex;
        
        if (currentPoseReadout)
            currentPoseReadout.text = "Current Pose: " + currentClipToRecord.name;
        
    }
    
    public void PreviousPose()
    {
        if(Application.isPlaying == false)
            return;
        
        
        currentPoseIndex--;

        if(currentPoseIndex < 0)
            currentPoseIndex = handPoseAnimations.Count - 1;
        
        currentClipToRecord = handPoseAnimations[currentPoseIndex];
            
        // Play the animation.
        avatarAnimator.Play(currentClipToRecord.name);
        
        if(currentPoseIndexReadout)
            currentPoseIndexReadout.text = "Current Pose Index: " + currentPoseIndex;
        
        if (currentPoseReadout)
            currentPoseReadout.text = "Current Pose: " + currentClipToRecord.name;
    }


    public void FinishHandPoseProcess()
    {
        bool completedAllPoses = true;
        for (int i = 0; i < handPoseAnimations.Count - 1; i++)
        {
            if(PoseCompletedChecklist[i] == false)
            {
                completedAllPoses = false;
                
                Debug.Log("Please complete pose: " + i + " before finishing.");
            }
        }
        
        if(completedAllPoses == false)
        {
            //return;
        }

        if (PoseCompletedChecklist[handPoseAnimations.Count - 1])
        {
            // Play the last animation for IK Targeting and record.
            currentPoseIndex = handPoseAnimations.Count - 1;
            currentClipToRecord = handPoseAnimations[currentPoseIndex];
            avatarAnimator.Play(currentClipToRecord.name);
        
            Invoke(nameof(StartCopyHandsForIKRotation), 0.5f);
        }

        Invoke(nameof(ConvertHandPosesToJSON), 1.0f);
    }

    public void UpdatePoseCompletionCount()
    {
        int completedPoseCount = 0;
        
        foreach (var key in PoseCompletedChecklist.Values)
        {
            if(key == true)
                completedPoseCount++;
        }

        poseCompletedCount = completedPoseCount;
        
        if (poseCompletionReadout)
            poseCompletionReadout.text = "Pose Completion: " + poseCompletedCount + " / " + handPoseAnimations.Count;
    }
}



[Serializable]
public class AvatarModData
{
    [SerializeField]
    public string avatarName;
    
    [SerializeField]
    public List<HVRHandPose> avatarHandPoses;
    
    public Quaternion rightHandIKRotation;
    public Quaternion leftHandIKRotation;

    public Vector3 rightHandIKRotationEuler;
    public Vector3 leftHandIKRotationEuler;
}
