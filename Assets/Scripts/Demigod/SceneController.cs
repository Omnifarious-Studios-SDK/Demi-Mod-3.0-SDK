using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SceneController : MonoBehaviour
{
    public GameObject playerStartPoint;
    public GameObject enemySpawnpointsHolder;

    public bool thisSceneUsesUmbraOcclusionCulling = true;
    
    // Fog and lights aren't stored here. The game reads them from the scene when the map loads.

    public List<DemigodProp> propsInScene = new List<DemigodProp>();

    // Only used by maps rebuilt from an older mod. Leave these empty on a new map.
    [Header("Carried lighting (rebuilt maps only)")]
    public LightProbes carriedLightProbes;
    public float[] carriedAmbientProbe;
    public Cubemap carriedDefaultReflection;
}
