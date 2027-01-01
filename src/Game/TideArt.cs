using UnityEngine;

namespace CrabTogether
{
    // Original inventory illustrations. Render once at runtime, no external assets.
    internal static class TideArt
    {
        const int Ink=0x1a3448,White=0xfff0ce,Red=0xff6949,Dark=0xc84239,
            Gold=0xffca51,Sea=0x23c1b0,Shade=0x087c84;
        static bool Oval(float x,float y,float a,float b){return x*x/(a*a)+y*y/(b*b)<=1;}
        static float Dist(float x,float y,float ax,float ay,float bx,float by)
        {
            float dx=bx-ax,dy=by-ay;
            float t=Mathf.Clamp01(((x-ax)*dx+(y-ay)*dy)/(dx*dx+dy*dy));
            return Mathf.Sqrt((x-ax-t*dx)*(x-ax-t*dx)+(y-ay-t*dy)*(y-ay-t*dy));
        }
        static int Small(float x,float y,int type)
        {
            int c=0;
            float u=x*.94f-y*.342f,v=x*.342f+y*.94f;
            float q=Mathf.Abs(u);
            const int Steel=0x8fbaca,Blue=0x277da4;
            if(type==1) // fluted shell
            {
                float r=Mathf.Sqrt(x*x+(y+28)*(y+28)),a=Mathf.Atan2(x,y+28);
                float edge=70+5*Mathf.Cos(a*14);
                if(Oval(x,y+31,27,12))c=Ink;
                if(Oval(x,y+31,23,8))c=Gold;
                if(Mathf.Abs(a)<1.22f && r<edge)c=Ink;
                if(Mathf.Abs(a)<1.16f && r<edge-4 && r>3)
                {
                    c=Mathf.Cos(a*14)<-.7f?Dark:Mathf.Sin(a*14)<-.4f?0xffb26f:Red;
                    if(r>edge-11)c=White;
                    if(r<24)c=Gold;
                }
                if(Oval(x,y+17,14,14))c=Ink;
                if(Oval(x,y+17,11,11))c=0xc4f8ff;
                if(Oval(x-3,y+13,5,5))c=White;
            }
            if(type==2) // pop tab
            {
                u=x*.88f-y*.47f;v=y*.88f+x*.47f;q=Mathf.Abs(u);
                if(Oval(u,Mathf.Max(0,Mathf.Abs(v)-22),31,29))c=Ink;
                if(Oval(u,Mathf.Max(0,Mathf.Abs(v)-22),27,25))c=u>15?Blue:Steel;
                if(Oval(u,Mathf.Max(0,Mathf.Abs(v)-18),23,24))c=White;
                if(Oval(u,v+19,18,20))c=Ink;
                if(Oval(u,v+19,14,16))c=0;
                if(Oval(u,v-22,18,14))c=Ink;
                if(Oval(u,v-22,14,10))c=0;
                if(Oval(u,v-4,10,10))c=Ink;
                if(Oval(u,v-4,7,7))c=Red;
                if(Dist(u,v,-42,0,42,0)<5)c=Dark;
                if(Dist(u,v,-42,1,42,1)<2)c=Red;
            }
            if(type==3)
            {
                if(Dist(q,v,0,0,24,46)<8 || Dist(q,v,0,0,18,-29)<8)c=Ink;
                if(Dist(q,v,0,0,24,46)<4 || Dist(q,v,0,0,18,-29)<4)c=White;
                if(Oval(q-20,v+31,19,20))c=Ink;
                if(Oval(q-20,v+31,15,16))c=u<0?Sea:Red;
                if(Oval(q-20,v+31,9,10))c=Ink;
                if(Oval(q-20,v+31,6,7))c=0;
                if(Oval(u,v,11,11))c=Ink;
                if(Oval(u,v,7,7))c=Gold;
            }
            if(type==4)
            {
                if(Oval(u+4,v+35,19,20))c=Ink;
                if(Oval(u+4,v+35,15,16))c=Gold;
                if(Oval(u,v,39,44) && (v<2 || u< -5-v*.24f || u>4+v*.26f))c=Ink;
                if(Oval(u,v,35,40) && (v< -3 || u< -9-v*.24f || u>8+v*.26f))c=u>17||v< -23?Dark:Red;
                if(Oval(u+22,v-4,6,13))c=White;
                if(Oval(u+11,v+17,4,4))c=Gold;
            }
            if(type==6)
            {
                u=x*.866f-y*.5f;v=x*.5f+y*.866f;q=Mathf.Abs(u);
                if(q<13 && v>28 && v<52)c=Ink;
                if(q<9 && v>28 && v<49)c=0xc56e34;
                if(q<14 && v<33 && v>0 || q<18 && v>27 && v<38 || Oval(u,Mathf.Max(0,Mathf.Abs(v+15)-20),27,19))c=Ink;
                if(q<10 && v<31 && v>0 || q<14 && v>30 && v<35 || Oval(u,Mathf.Max(0,Mathf.Abs(v+15)-20),23,15))c=u<12?Sea:Shade;
                if(q<16 && v> -36 && v<1)c=Ink;
                if(q<13 && v> -33 && v< -2)c=White;
                if(Oval(u,v+17,7,7))c=Red;
                if(u< -16 && u> -21 && v< -4 && v> -24)c=White;
            }
            if(type==7)
            {
                float r=Mathf.Sqrt(x*x+y*y),edge=45+4*Mathf.Cos(16*Mathf.Atan2(x,y));
                if(r<edge)c=Ink;
                if(r<edge-4)c=Gold;
                if(r<36)c=Dark;
                if(r<31)c=Red;
                float k=Mathf.Abs(x);
                if(Dist(k,y,15,-22,0,0)<3||Dist(k,y,0,0,16,19)<3||Dist(k,y,7,9,7,24)<3||Dist(k,y,7,9,23,12)<3)c=White;
            }
            if(type==8)
            {
                float r=Mathf.Sqrt(x*x+(y+4)*(y+4));
                if(y> -4 && r<45 && r>29)c=Ink;
                if(y> -4 && r<41 && r>33)c=Gold;
                if(Oval(Mathf.Abs(x)-34,y+10,17,25))c=Ink;
                if(Oval(Mathf.Abs(x)-34,y+10,13,21))c=Sea;
                if(Oval(Mathf.Abs(x)-29,y+10,6,18))c=White;
                if(Mathf.Abs(x)<12 && Mathf.Abs(x)%8<4 && Mathf.Abs(y+2)<16-Mathf.Abs(x))c=Red;
            }
            if(type==9 || type==10)
            {
                float r=Mathf.Sqrt(x*x+y*y);
                if(r<44)c=Ink;
                if(r<40)c=type==9?Blue:Sea;
                if(type==9 && (Dist(x,Mathf.Abs(y),-21,0,1,19)<5 || Dist(x,y,-20,0,21,0)<5))c=White;
                if(type==10 && (Dist(x,y,-22,0,-6,-15)<6 || Dist(x,y,-6,-15,22,17)<6))c=White;
            }
            if(Mathf.Abs(x-43)+Mathf.Abs(y-37)*.7f<6)c=Gold;
            return c;
        }
        static int Kit(float x,float y)
        {
            float u=x*.985f-y*.17f,v=x*.17f+y*.985f;
            float a=Mathf.Abs(u);
            int c=0;
            float loop=Dist(u,v,-12,35,12,35);
            if(loop<14 && loop>4)c=Ink;
            if(loop<11 && loop>7)c=Gold;
            float dx=Mathf.Max(0,a-36),dy=Mathf.Max(0,Mathf.Abs(v+4)-25);
            if(dx*dx+dy*dy<144)c=Ink;
            if(dx*dx+dy*dy<64)c=v< -27?Shade:Sea;
            if(a>29 && a<35 && c!=0 && v<29 && v> -36)c=Shade;
            if(Dist(u,v,-40,17,40,17)<13)c=Ink;
            if(Dist(u,v,-40,17,40,17)<9)c=v>19?Gold:Red;
            if(Dist(u,v,-39,22,-13,22)<2)c=White;
            if(Oval(a-32,v+17,4,4))c=Ink;
            if(Oval(a-32,v+16,2,2))c=Gold;
            if(Oval(u,v+2,20,21))c=Ink;
            if(Oval(u,v+2,16,17))c=Gold;
            if(Oval(u,v+1,12,12))c=Red;
            if(Oval(u,v+1,8,8))c=White;
            if(Oval(u,v+1,4,4))c=Ink;
            if(Mathf.Abs(u-45)+.55f*Mathf.Abs(v-40)<6 || Mathf.Abs(u+45)+.6f*Mathf.Abs(v+43)<5)c=Gold;
            return c;
        }
        static int Badge(float x,float y,int type)
        {
            float r=Mathf.Sqrt(x*x+y*y);
            if(r>46)return 0;
            if(r>41)return Ink;
            if(r>36)return Gold;
            if(type==12)return Mathf.Min(Dist(x,y,-18,0,18,0),Dist(x,y,0,-18,0,18))<7?White:Red;
            if(Mathf.Abs(x)<23 && y<23-Mathf.Abs(x)*.3f && y>Mathf.Abs(x)*.8f-28)
                return Mathf.Abs(x)<4?Gold:White;
            return Shade;
        }
        static int Paint(float x,float y,int type)
        {
            float u=x*.94f-y*.342f,v=x*.342f+y*.94f;
            if(type==11)return Kit(x,y);
            if(type>=12)return Badge(x,y,type);
            if(type!=0 && type!=5)return Small(x,y,type);
            int c=0;
            float d=Mathf.Sqrt((x+8)*(x+8)+(y+10)*(y+10));
            if(d<45 && d>38 && (x<0||y<0))c=Ink;
            if(d<43 && d>40 && (x<0||y<0))c=Gold;
            if(type==0)
            {
                if(Mathf.Abs(u)<34 && Mathf.Abs(v)<32 || Oval(u,v+32,34,12))c=Ink;
                if(Mathf.Abs(u)<31 && Mathf.Abs(v)<32 || Oval(u,v+32,31,9))c=White;
                if(Mathf.Abs(u)<30 && v<32 && v> -32+u*u*.008f-5)c=u>15?Shade:Sea;
                if(v> -25+u*u*.007f && v<10+u*u*.007f && Mathf.Abs(u)<30)c=White;
                if(Oval(u,v+7,13,12))c=Dark;
                if(Oval(u,v+5,12,10))c=Red;
                if(Oval(Mathf.Abs(u)-12,v,6,6) && Mathf.Abs(v)>2)c=Red;
                if(Oval(Mathf.Abs(u)-5,v+4,2,3))c=Ink;
                if(Oval(u,v-32,35,14))c=Ink;
                if(Oval(u,v-32,32,11))c=White;
                if(Oval(u,v-32,27,8))c=Shade;
                if(Oval(u+5,v-37,10,14))c=Ink;
                if(Oval(u+5,v-37,7,11))c=Gold;
                if(Oval(u+5,v-40,4,5))c=Shade;
                if(u< -19 && u> -24 && v>12 && v<18)c=White;
            }
            else
            {
                if(Mathf.Abs(u)<7 && v> -49 && v<50)c=Ink;
                if(Mathf.Abs(u)<4 && v> -46 && v<50)c=Gold;
                if(Oval(u,v-47,9,9))c=Ink;
                if(Oval(u,v-47,6,6))c=Red;
                if(Oval(u,v+1,29,36))c=Ink;
                if(Oval(u,v+1,26,33))
                {
                    float band=v-u*u*.009f;
                    c=band>8?(u>13?Dark:Red):band> -6?White:band> -14?Gold:(u>11?Shade:Sea);
                    if(Oval(u+10,v-18,5,7))c=White;
                }
                if(Oval(u,v+4,10,10))c=Ink;
                if(Oval(u,v+4,7,7))c=Gold;
                if(Oval(u,v+4,4,4))c=Shade;
            }
            if(Mathf.Abs(x-43)*.7f+Mathf.Abs(y-32)*.5f<5)c=Gold;
            if(Oval(x+45,y-24,6,6) && !Oval(x+45,y-24,3,3))c=White;
            return c;
        }
        internal static Sprite Icon(int type)
        {
            var tex=new Texture2D(128,128,TextureFormat.RGBA32,false);
            var pixels=new Color32[128*128];
            for(int y=0;y<128;y++)for(int x=0;x<128;x++)
            {
                int c=Paint(x-64,y-64,type);
                pixels[x+128*y]=new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,(byte)(c==0?0:255));
            }
            tex.SetPixels32(pixels);tex.Apply(false,true);
            var sprite=Sprite.Create(tex,new Rect(0,0,128,128),new Vector2(.5f,.5f),100);
            sprite.hideFlags=tex.hideFlags=HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}