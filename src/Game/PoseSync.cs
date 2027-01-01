using System;
using System.IO;
using UnityEngine;

namespace CrabTogether
{
    internal static class PoseSync
    {
        internal static void Write(BinaryWriter w,Animator a)
        {
            int n=a!=null && a.isInitialized ? Math.Min(12,a.layerCount) : 0;
            w.Write((byte)n);
            for(int i=0;i<n;i++)
            {
                var state=a.IsInTransition(i)?a.GetNextAnimatorStateInfo(i):a.GetCurrentAnimatorStateInfo(i);
                w.Write(state.fullPathHash); w.Write(state.normalizedTime);
                w.Write((byte)Mathf.RoundToInt(Mathf.Clamp01(a.GetLayerWeight(i))*255));
            }
        }
        internal static void Play(Animator a,byte[] data,int at)
        {
            if(a==null || !a.isInitialized || data==null)return;
            int count=Math.Min(data[at++],a.layerCount);
            for(int i=0;i<count;i++,at+=9)
            {
                int hash=BitConverter.ToInt32(data,at);
                float t=BitConverter.ToSingle(data,at+4);
                if(hash==0 || float.IsNaN(t) || Math.Abs(t)>10000000 || !a.HasState(i,hash))continue;
                if(i>0)a.SetLayerWeight(i,data[at+8]/255f);
                var state=a.GetCurrentAnimatorStateInfo(i);
                if(state.fullPathHash!=hash || a.IsInTransition(i) || Math.Abs(state.normalizedTime-t)>0.08f)
                    a.Play(hash,i,t);
            }
        }
        internal static void WriteWeapon(BinaryWriter w,PlayerView v)
        {
            int slot=0;
            if(v!=null && v.forkMR!=null && v.forkMR.enabled && v.forkMR.gameObject.activeInHierarchy)
                slot=1+Math.Max(0,v.forkMeshes==null?0:Array.IndexOf(v.forkMeshes,v.forkMF.sharedMesh));
            w.Write((byte)Math.Min(255,slot));
            Write(w,v==null?null:v.anim);
        }
    }
}