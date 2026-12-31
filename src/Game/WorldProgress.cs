using System;
using System.Collections.Generic;
using System.IO;

namespace CrabTogether
{
    internal static partial class WorldSync
    {
        static bool hostTasks;
        static readonly Dictionary<uint,ProgressData.ProgressBool> flags=new Dictionary<uint,ProgressData.ProgressBool>();
        static readonly HashSet<uint> known=new HashSet<uint>();
        static readonly HashSet<uint> journal=new HashSet<uint>();
        static readonly List<uint> changes=new List<uint>();
        static void ClearProgress()
        {
            flags.Clear();known.Clear();journal.Clear();changes.Clear();hostTasks=false;
        }
        static void Register(ProgressData.ProgressBool flag,int area,Enum code)
        {
            if(flag==null || !Enum.IsDefined(code.GetType(),code))return;
            string n=code.ToString();
            // Advancing these without the matching inventory can remove a quest pickup.
            if(n=="PearlPickedUp" || n=="DollyAcquired" || n=="GotFirstShell" ||
               (area==4 && (n.EndsWith("Map",StringComparison.Ordinal) || n=="LeftCitySincePlacingMap")))return;
            if(n=="NotSelected" || n.StartsWith("BlockAchievement",StringComparison.Ordinal) ||
               n=="PointOfNoReturnActive" || n=="TopodaReset" || n=="HermitHomeTimer")return;
            int value=Convert.ToInt32(code);
            if(value<0 || value>=0x1000000)return;
            uint id=((uint)area<<24)|(uint)value;
            flags[id]=flag;
            if(flag.unlocked)known.Add(id);
        }
        static void MapProgress()
        {
            // Baseline the active save. Never upload historical completion on joining a room.
            foreach(var b in save.shallowsBools)if(b!=null)Register(b,1,b.id);
            foreach(var b in save.expiredGroveBools)if(b!=null)Register(b,2,b.id);
            foreach(var b in save.openOceanBools)if(b!=null)Register(b,3,b.id);
            foreach(var b in save.newCarciniaBools)if(b!=null)Register(b,4,b.id);
            foreach(var b in save.scuttleportBools)if(b!=null)Register(b,5,b.id);
            foreach(var b in save.theUnfathomBools)if(b!=null)Register(b,6,b.id);
            foreach(var b in save.theBleachedCityBools)if(b!=null)Register(b,7,b.id);
            foreach(var b in save.trashIslandBools)if(b!=null)Register(b,8,b.id);
        }
        static void TrackProgress()
        {
            if(flags.Count==0){MapProgress();return;}
            changes.Clear();
            foreach(var pair in flags)
            {
                if(!pair.Value.unlocked || !known.Add(pair.Key))continue;
                if(!Hosting && (!Linked || !hostTasks))continue;
                journal.Add(pair.Key);
                changes.Add(pair.Key);
            }
            if(changes.Count!=0)SendProgress(Hosting ? null : server,changes);
        }
        static void SendProgress(RemotePeer target,ICollection<uint> ids)
        {
            if(ids.Count==0 || ids.Count>512)return;
            Action<BinaryWriter> payload=delegate(BinaryWriter w)
            {
                w.Write((ushort)ids.Count);
                foreach(uint id in ids)w.Write(id);
            };
            if(target==null)SendAll(Op.Progress,payload);
            else Send(target,Op.Progress,payload);
        }
        static void MergeProgress(BinaryReader r,bool forward)
        {
            int count=r.ReadUInt16();
            if(count<1 || count>(forward ? 32 : 512) || r.BaseStream.Length-r.BaseStream.Position!=4*count)return;
            if(flags.Count==0)MapProgress();
            changes.Clear();
            for(int i=0;i<count;i++)
            {
                uint id=r.ReadUInt32();
                ProgressData.ProgressBool flag;
                if(!flags.TryGetValue(id,out flag) || flag.unlocked || !known.Add(id))continue;
                flag.unlocked=true;
                journal.Add(id);
                changes.Add(id);
            }
            if(changes.Count==0)return;
            if(forward)SendProgress(null,changes);
            Plugin.Log.LogInfo("[World] 合并本房间新增任务标记 "+changes.Count);
            GameManager.instance.RunProgressEvent();
        }
    }
}
