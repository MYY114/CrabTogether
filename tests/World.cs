using System;
using UnityEngine;
public class SteamManager {private bool m_bInitialized=true;}
namespace UnityEngine {
 public class Object{public static T FindObjectOfType<T>() where T:new(){return new T();}}
 public static class Time{public static float unscaledTime,deltaTime=0.01f;}
 public struct Vector3{public float x,y,z;public Vector3(float a,float b,float c){x=a;y=b;z=c;}public static Vector3 zero;
#if COMBAT
 public static Vector3 Lerp(Vector3 a,Vector3 b,float t){return new Vector3(a.x+(b.x-a.x)*t,a.y+(b.y-a.y)*t,a.z+(b.z-a.z)*t);}
 public static Vector3 MoveTowards(Vector3 a,Vector3 b,float d){float length=(b-a).magnitude;return length<=d?b:Lerp(a,b,d/length);}
 public static Vector3 operator -(Vector3 a,Vector3 b){return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);}
 public float sqrMagnitude{get{return x*x+y*y+z*z;}}
#endif
 public float magnitude{get{return (float)Math.Sqrt(x*x+y*y+z*z);}}}
 public class Transform{public Vector3 position,eulerAngles;
#if COMBAT
 public string name="Fixture";public Transform parent;
 public int GetSiblingIndex(){return 0;} public Transform GetChild(int n){return this;}
 public void SetPositionAndRotation(Vector3 pos,Quaternion rot){position=pos;}
#endif
 }
 public class RuntimeAnimatorController{}
 public enum AnimatorControllerParameterType{Float=1,Int=3,Bool=4,Trigger=9}
 public class AnimatorControllerParameter{public int nameHash; public AnimatorControllerParameterType type;public AnimatorControllerParameter(int h){nameHash=h;type=(AnimatorControllerParameterType)h;}}
 public class Animator{
  public RuntimeAnimatorController runtimeAnimatorController=new RuntimeAnimatorController();
  public AnimatorControllerParameter[] parameters={new AnimatorControllerParameter(1),new AnimatorControllerParameter(3),new AnimatorControllerParameter(4),new AnimatorControllerParameter(9)};
  public float GetFloat(int i){return 1.25f;} public int GetInteger(int i){return 12;} public bool GetBool(int i){return true;}
 }
}
public class Player
#if COMBAT
 : Entity
#endif
{
 public bool inCutscene;
 public static Player singlePlayer=new Player();
 public Transform transform=new Transform();public Vector3 velocity=new Vector3(3,4,0);
 public View view=new View();public Ground groundDetector=new Ground();
 public class Ground{public bool touchingGround=true;}
 public class View{public Transform transform=new Transform{eulerAngles=new Vector3(0,90,0)};public Animator anim=new Animator();}
}
public class Plugin{
 public static Plugin Log=new Plugin();public void LogError(string s){Console.WriteLine("ERROR "+s);} public void LogInfo(string s){Console.WriteLine(s);}public void LogWarning(string s){Console.WriteLine("WARN "+s);}
}
public class ModMenu{public static string Last=""; public static void AddChat(string s){Last=s;}}

