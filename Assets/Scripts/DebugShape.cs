using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Finds and toggles the debug marker meshes on a weapon or avatar so they can be hidden before export.</summary>
public class DebugShape : MonoBehaviour
{
    public List<MeshRenderer> debugShapeMeshRenderers = new List<MeshRenderer>();
    
    
    [ContextMenu("Enable Shapes")]
    public void EnableShapes()
    {
        foreach (var meshRenderer in debugShapeMeshRenderers)
        {
            if (meshRenderer != null)
            {
                meshRenderer.enabled = true;
            }
        }
    }
    
    [ContextMenu("Disable Shapes")]
    public void DisableShapes()
    {
        foreach (var meshRenderer in debugShapeMeshRenderers)
        {
            if (meshRenderer != null)
            {
                meshRenderer.enabled = false;
            }
        }
    }
    
    
    [ContextMenu("Find Shapes")]
    public void FindShapes()
    {
        var meshRenderers = transform.GetComponentsInChildren<MeshRenderer>(true);
        foreach (var meshRenderer in meshRenderers)
        {
            if (debugShapeMeshRenderers.Contains(meshRenderer) == false)
            {
                debugShapeMeshRenderers.Add(meshRenderer);
            }
        }
    }
}
