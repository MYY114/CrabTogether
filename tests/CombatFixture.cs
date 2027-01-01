// Deliberately small game doubles for invoking the real HarmonyX hooks without a game or save file.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace UnityEngine
{
    public struct Quaternion {public static Quaternion identity;}
    public static class Mathf
    {
        public static float DeltaAngle(float a,float b){return (b-a+540f)%360f-180f;}
        public static float LerpAngle(float a,float b,float t){return a+DeltaAngle(a,b)*t;}
    }
    public class Rigidbody{public bool isKinematic=false;public Vector3 velocity;}
    public class GameObject
    {
        public Transform transform=new Transform();
        public Scene scene=new Scene{name="Shallows"};
        public bool activeSelf=true;
        public bool activeInHierarchy {get{return activeSelf;}}
        public void SetActive(bool b){activeSelf=b;}
    }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene{public string name;public bool isLoaded{get{return true;}}}
    public static class SceneManager{public static void MoveGameObjectToScene(GameObject o,Scene s){o.scene=s;}}
}
public class SaveStateKillableEntity{public bool isDuplicate;public string UUID;}
public class EnemyStats{public string ID="TrainingCrab";}
public class HitEvent{
    public Entity source;
    public float damage;
    public HitEvent(Entity e){}
}
public class Entity
{
    public float health=100, startingHealth=100;
    public bool dead, isInvincible;
    public void SetHealth(float h){health=h;}
    [MethodImpl(MethodImplOptions.NoInlining)]
    public virtual bool TakeDamage(HitEvent hit)
    {
        health=Math.Max(0,health-hit.damage);
        if(health>0)return false;
        Die(hit); GameManager.events.TriggerEntityKilled(hit);return true;
    }
    public void TakeDamage(float n){TakeDamage(new HitEvent(this){damage=n});}
    public virtual void Die(HitEvent h){dead=true;}
}
public class ItemDrop{public GameObject item=new GameObject();}
public class DropData
{
    public ItemDrop[] dropTable={new ItemDrop(),new ItemDrop()};
    public int selected=-1,count;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public GameObject DropSelection(int index){count++;selected=index;return new GameObject();}
}
public class Enemy : Entity
{
    public static List<Enemy> allEnemies=new List<Enemy>();
    public readonly GameObject gameObject=new GameObject();
    public Rigidbody rb=new Rigidbody();
    public Transform transform {get{return gameObject.transform;}}
    public readonly EnemyStats enemyStats=new EnemyStats();
    SaveStateKillableEntity state;
    public T GetComponent<T>() where T:class{return state as T;}
    public Enemy(string key){state=new SaveStateKillableEntity{UUID=key};allEnemies.Add(this);}
    public bool isBoss,aggro,isAlly;
    public float poise=50;
    public int kills,rolls,clips,localDrop,phase;
    public float GetCurrentPoise(){return poise;}
    public float GetMaxPoise(){return 50;}
    public void SetPoise(float p){poise=p;}
    public DropData[] dropData={new DropData()};
    public void Aggro(){if(!aggro)TriggerAggro();}
    [MethodImpl(MethodImplOptions.NoInlining)]
    protected virtual void TriggerAggro(){aggro=true;}
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override void Die(HitEvent hit)
    {
        if(dead)return;
        dead=true;kills++;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public int CalculateClipsToDrop(){rolls++;return 21+localDrop;}
    [MethodImpl(MethodImplOptions.NoInlining)]
    void SpawnDrops(){dropData[0].DropSelection(localDrop);}
    public void Rewards(){clips=CalculateClipsToDrop();SpawnDrops();}
    public void Hit(float n){TakeDamage(new HitEvent(this){damage=n,source=Player.singlePlayer});}
}
public class TestBoss : Enemy
{
    public TestBoss():base("boss"){isBoss=true;}
    public override void Die(HitEvent h){if(phase==0){phase++;health=100;return;}base.Die(h);}
}
public class ExtraFocusTarget : Enemy{public ExtraFocusTarget():base("focus"){}}
public class MultiEnemy : Enemy{public MultiEnemy():base("multi"){}}
public class ProgressData
{
    public enum Flag {NotSelected,Existing,GotStringQuest,FrontGateOpened,PointOfNoReturnActive,NewFlag,Extra}
    public class ProgressBool{public bool unlocked;public Flag id;}
    public int newGamePlus;
    public List<ProgressBool> shallowsBools=new List<ProgressBool>(),expiredGroveBools=new List<ProgressBool>(),
        openOceanBools=new List<ProgressBool>(),newCarciniaBools=new List<ProgressBool>(),scuttleportBools=new List<ProgressBool>(),
        theUnfathomBools=new List<ProgressBool>(),theBleachedCityBools=new List<ProgressBool>(),trashIslandBools=new List<ProgressBool>();
    public ProgressData(){foreach(Flag f in Enum.GetValues(typeof(Flag)))shallowsBools.Add(new ProgressBool{id=f});}
}
public class CrabFile{public static CrabFile current=new CrabFile();public ProgressData progressData=new ProgressData();}
public class BossWarpManager{public static bool inBossScenario;}
public class GameManager{
    public static GameManager instance=new GameManager(),events=instance;
    public int progressChecks,deathCalls;
    public void RunProgressEvent(){progressChecks++;}
    public void TriggerEntityKilled(HitEvent h){deathCalls++;}
}
