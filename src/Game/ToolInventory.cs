using System;
using System.Collections.Generic;
using UnityEngine;

namespace CrabTogether
{
    internal static partial class TideItems
    {
        static readonly string[] Kinds={"杂物","护符","外壳","服装","技能","月螺壳","成长","其他"};
        static void ToolsList(List<Entry> entries,Action back)
        {
            if(back!=null)entries.Add(new Entry(9,"返回","返回","返回上一级。",back));
            choices=entries;refresh=true;
        }
        static void Ask(string title,string detail,Action confirm,Action cancel)
        {
            var file=CrabFile.current;
            ToolsList(new List<Entry>{
                new Entry(9,"取消","取消",title+"\n"+detail,cancel),
                new Entry(10,title,"确认",detail,delegate{
                    if(!toolsOpen || !Ready(Player.singlePlayer) || file==null || file!=CrabFile.current){
                        TideTravel.Say("角色或存档已变化，请重新选择");ShowTools();return;
                    }
                    confirm();
                })
            },null);
        }
        static void WalletPage(bool crystal)
        {
            var currency=crystal?InventoryData.CURRENCY.UmamiCrystals:InventoryData.CURRENCY.Clips;
            var inv=CrabFile.current.inventoryData;
            string label=crystal?"鲜味水晶":"微塑料";
            int amount=inv.wallet[currency];
            var entries=new List<Entry>();
            Action again=delegate{WalletPage(crystal);};
            foreach(int step in crystal?new[]{1,10,50,100,500,1000}:new[]{10,100,1000,5000,10000,100000})
            {
                int add=step;
                string detail=label+"    现有 "+amount+"\n增加 "+add+"，将随游戏存档。";
                entries.Add(new Entry(crystal?5:0,label,"+"+add,detail,delegate{
                    Ask("增加 "+add,detail,delegate{
                        int before=inv.wallet[currency];
                        if(before>int.MaxValue-add){TideTravel.Say("超出钱包上限");again();return;}
                        inv.wallet.AddCurrency(currency,add,true);
                        TideTravel.Say(label+"    "+before+" → "+inv.wallet[currency]);again();
                    },again);
                }));
            }
            ToolsList(entries,ShowTools);
        }
        static int Kind(CollectableItemData i)
        {
            if(i is JunkCollectable)return 0;
            if(i is StowawayCollectable)return 1;
            if(i is ShellCollectable)return 2;
            if(i is CostumeCollectable)return 3;
            if(i is AdaptationCollectable)return 4;
            if(i is MSSCollectable)return 5;
            if(i is HiddenCollectable)return 6;
            return 7;
        }
        static List<CollectableItemData> Stock(int kind)
        {
            var inv=CrabFile.current.inventoryData;
            var result=new List<CollectableItemData>();
            var seen=new HashSet<string>();
            foreach(var i in InventoryMasterList.staticList)
                if(i!=null && Kind(i)==kind && !i.name.EndsWith("_EmptySpace") && seen.Add(i.name) && inv[i]!=null)
                    result.Add(i);
            return result;
        }
        static void Categories()
        {
            var entries=new List<Entry>();
            for(int k=0;k<Kinds.Length;k++)
            {
                int kind=k;
                int count=Stock(kind).Count;
                if(count==0)continue;
                entries.Add(new Entry(new[]{11,1,5,0,7,6,12,8}[k],Kinds[k],Kinds[k],
                    "共 "+count+" 项。"+(k==2?"添加外壳发现记录，不自动换壳。":k==5?"激活对应的月螺壳。":k==6?"修改成长记录会影响角色属性。":"选择要添加的物品。"),
                    delegate{Browse(kind,0);}));
            }
            ToolsList(entries,ShowTools);
        }
        static string ItemName(CollectableItemData i)
        {
            string name="";
            try{name=i.GetLocalizedName();}catch(Exception){}
            if(string.IsNullOrEmpty(name) || name.StartsWith("LOC:"))
            {
                switch(i.name){
                    case "Level_ATK":return "攻击等级";
                    case "Level_DEF":return "防御等级";
                    case "Level_VIT":return "生命等级";
                    case "Level_RES":return "抗性等级";
                    case "Level_MSG":return "鲜味等级";
                    case "SpentRelic":return "叉子强化";
                    case "UmamiTraining":return "鲜味训练";
                    case "WhorlHusk":return "螺壳碎片";
                }
                name=i.name.Replace("Inv_Shell_","").Replace("Stowaway_","");
            }
            return Clean(name,48);
        }
        static int Limit(CollectableItemData i)
        {
            if(i is AdaptationCollectable)return 3;
            if(i.isUnique || i is ShellCollectable || i is CostumeCollectable || i is MSSCollectable)return 1;
            return i.max>0?i.max:99;
        }
        static void Navigation(List<Entry> entries,int page,int total,Action<int> jump,Action back)
        {
            int last=(total-1)/10;
            if(last>0)
            {
                string text="第 "+(page+1)+" / "+(last+1)+" 页，共 "+total+" 项。";
                entries.Add(new Entry(9,"上一页","上页",text,delegate{jump(page==0?last:page-1);}));
                entries.Add(new Entry(10,"下一页","下页",text,delegate{jump(page==last?0:page+1);}));
            }
            ToolsList(entries,back);
        }
        static void Browse(int kind,int page)
        {
            var stock=Stock(kind);
            var entries=new List<Entry>();
            var inv=CrabFile.current.inventoryData;
            for(int n=page*10;n<Math.Min(stock.Count,page*10+10);n++)
            {
                var item=stock[n];
                string name=ItemName(item);
                string detail=Kinds[kind]+"   "+(page+1)+"/"+((stock.Count+9)/10)+"   已有 "+inv[item].amount+" / "+Limit(item)+"\n"+(kind==2?"添加发现记录，不自动装备。":kind==5?"激活该月螺壳。":kind==6?"修改成长记录会影响角色属性。":"选择增加的数量。");
                var entry=new Entry(kind==1?1:11,name,Clean(name,6),detail,delegate{Amounts(item,kind,page);});
                try{entry.picture=item.GetIcon();}catch(Exception){}
                entries.Add(entry);
            }
            Navigation(entries,page,stock.Count,x=>Browse(kind,x),Categories);
        }
        static void Amounts(CollectableItemData item,int kind,int page)
        {
            var inv=CrabFile.current.inventoryData;
            string name=ItemName(item);
            int before=inv[item].amount;
            int room=Limit(item)-before;
            Action back=delegate{Browse(kind,page);};
            if(room<=0){TideTravel.Say(name+" 已达上限");return;}
            var entries=new List<Entry>();
            var seen=new HashSet<int>();
            foreach(int step in new[]{1,5,10,room})
            {
                int add=step;
                if(add>room || !seen.Add(add))continue;
                string detail=name+"    "+before+" → "+(before+add)+"\n会影响当前存档和收集进度。";
                entries.Add(new Entry(10,name,"+"+add,detail,delegate{
                    Ask("添加 "+add+" 件",detail,delegate{
                        if(inv[item]==null || inv[item].amount!=before){TideTravel.Say("库存已变化，请重新选择");back();return;}
                        if(item.isBundle && item.bundledObjects!=null && item.bundledObjects.Length>0)
                        {
                            var changes=new Dictionary<CollectableItemData,int>();
                            foreach(var part in item.bundledObjects)if(part!=null)
                                changes[part]=add+(changes.ContainsKey(part)?changes[part]:0);
                            foreach(var pair in changes)if(inv[pair.Key]==null || inv[pair.Key].amount>Limit(pair.Key)-pair.Value){
                                TideTravel.Say("组合包超出库存上限");back();return;
                            }
                            for(int k=0;k<add;k++)item.Obtain();
                            TideTravel.Say("已打开 "+add+" 个"+name);
                        }
                        else
                        {
                            inv.AdjustAmount(item,add);
                            TideTravel.Say(name+"    "+before+" → "+inv[item].amount);
                        }
                        back();
                    },back);
                }));
            }
            ToolsList(entries,back);
        }
    }
}