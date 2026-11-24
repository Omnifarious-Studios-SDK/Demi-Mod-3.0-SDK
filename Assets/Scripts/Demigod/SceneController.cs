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
}
