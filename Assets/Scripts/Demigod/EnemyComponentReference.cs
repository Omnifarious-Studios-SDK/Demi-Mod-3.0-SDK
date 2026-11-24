using System.Collections;
using System.Collections.Generic;
using RootMotion.Dynamics;
using UnityEngine;

public class EnemyComponentReference : MonoBehaviour
{
    public EnemyType enemyType;
    
    public Animator anim;
    public PuppetMaster puppetMaster;
    public VRPuppet VRpuppet;
    
    public List<Rigidbody> enemyRigidbodies;
    
    public List<HVRGrabbable> puppetGrabbables;
    public List<HVRStabbable> puppetStabbables;
    public List<GrabberHelper> puppetGrabberHelpers;
    
    public Rigidbody mainEnemyRigidbody;
    
    public Transform[] spineBones;
    public Transform headBone;
    public Transform eyes;
    public Transform waistLine;
    public Transform rightPalmForward;
    public Transform leftPalmForward;
    public Transform chestForward;

    public Transform forwardPin;
    public Transform AimTransform;
}


/// <summary>
/// The enemy type an enemy mod behaves as. Must match the game's EnemyType in order, since mods store it as a number.
/// Only add new values at the end. NA, NA2, Unused2, EnemyMod, Pedestrian, LarvaeSpawn and the vehicle and turret
/// types only hold their place and are not meant for enemy mods.
/// </summary>
public enum EnemyType
{
    None, AgentMelee, FlyingMelee, AgentShooterRifle, Ninja, Robot, Biomutant, GiantRobot, NA, BasicCombatDrone,
    StretchAgent, StoneAgent, SteelAgent, Monk1, Unused2, TitanMonster, NA2, Raptor, Zombie, FlyingBlaster, NanoCyborgHeavy,
    Pedestrian, LarvaeSpawn, Mecha,

    EnemyMod,

    AttackHelicopter, Tank, Turret, MissileTurret,

    Policeman, Policewoman, FlyingShooter, Speedster, EnergyMelee, HeavyTrooper, Architect,

    // Powered agents that share the thug body.
    LightningAgent, FireAgent, EnergyFistAgent
}