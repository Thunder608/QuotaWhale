using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
namespace DeepSeekBadge{
 public sealed class OfficialTailAnimation:IDisposable{
  sealed class FrameInfo{public int W,H,X,Y,Delay,Dispose,Blend;public List<byte[]> Parts=new List<byte[]>();}
  readonly List<Bitmap> frames=new List<Bitmap>();readonly List<int> delays=new List<int>();int duration;
  public int Count{get{return frames.Count;}}public int DurationMs{get{return duration;}}
  static uint U32(byte[] a,int p){return ((uint)a[p]<<24)|((uint)a[p+1]<<16)|((uint)a[p+2]<<8)|a[p+3];}
  static int U16(byte[] a,int p){return (a[p]<<8)|a[p+1];}
  static byte[] Word(uint n){return new[]{(byte)(n>>24),(byte)(n>>16),(byte)(n>>8),(byte)n};}
  static byte[] Slice(byte[] a,int p,int n){var b=new byte[n];Buffer.BlockCopy(a,p,b,0,n);return b;}
  static uint CRC(byte[] a,byte[] b){uint c=0xffffffff;foreach(var bytes in new[]{a,b})foreach(byte x in bytes){c^=x;for(int i=0;i<8;i++)c=(c&1)!=0?0xedb88320u^(c>>1):c>>1;}return c^0xffffffff;}
  static void Chunk(Stream s,string t,byte[] d){byte[] type=System.Text.Encoding.ASCII.GetBytes(t),n=Word((uint)d.Length),crc=Word(CRC(type,d));s.Write(n,0,4);s.Write(type,0,4);s.Write(d,0,d.Length);s.Write(crc,0,4);}
  static Bitmap Decode(FrameInfo f,byte[] head,List<KeyValuePair<string,byte[]>> shared,byte[] sig){
   using(var ms=new MemoryStream()){ms.Write(sig,0,8);byte[] h=(byte[])head.Clone();Buffer.BlockCopy(Word((uint)f.W),0,h,0,4);Buffer.BlockCopy(Word((uint)f.H),0,h,4,4);Chunk(ms,"IHDR",h);
    foreach(var kv in shared)Chunk(ms,kv.Key,kv.Value);foreach(var d in f.Parts)Chunk(ms,"IDAT",d);Chunk(ms,"IEND",new byte[0]);ms.Position=0;
    using(var b=new Bitmap(ms))return new Bitmap(b);
   }
  }
  public OfficialTailAnimation(string path){
   var bytes=File.ReadAllBytes(path);if(bytes.Length<24||bytes.Length>1000000)throw new InvalidDataException("Invalid official image size");
   byte[] sig=Slice(bytes,0,8),head=null;int width=0,height=0,declared=0;
   var shared=new List<KeyValuePair<string,byte[]>>();var all=new List<FrameInfo>();FrameInfo cur=null;bool seenData=false;
   for(int p=8;p+12<=bytes.Length;){
    uint un=U32(bytes,p);if(un>1000000||p+12L+un>bytes.Length)throw new InvalidDataException("PNG chunk");int n=(int)un;string t=System.Text.Encoding.ASCII.GetString(bytes,p+4,4);byte[] d=Slice(bytes,p+8,n);p+=n+12;
    switch(t){
     case "IHDR":head=d;width=(int)U32(d,0);height=(int)U32(d,4);if(width<1||height<1||width>128||height>128)throw new InvalidDataException("PNG bounds");break;
     case "acTL":declared=(int)U32(d,0);if(declared<1||declared>120)throw new InvalidDataException("APNG count");break;
     case "fcTL":
      if(cur!=null)all.Add(cur);cur=new FrameInfo{W=(int)U32(d,4),H=(int)U32(d,8),X=(int)U32(d,12),Y=(int)U32(d,16),Delay=Math.Max(10,(int)Math.Round(1000.0*U16(d,20)/Math.Max(1,U16(d,22)==0?100:U16(d,22)))),Dispose=d[24],Blend=d[25]};
      if(cur.W<1||cur.H<1||cur.X<0||cur.Y<0||cur.X+cur.W>width||cur.Y+cur.H>height)throw new InvalidDataException("APNG bounds");break;
     case "IDAT":seenData=true;if(cur==null)throw new InvalidDataException("APNG default");cur.Parts.Add(d);break;
     case "fdAT":seenData=true;if(cur==null||d.Length<4)throw new InvalidDataException("APNG data");cur.Parts.Add(Slice(d,4,d.Length-4));break;
     case "IEND":p=bytes.Length;break;
     default:if(!seenData&&(t=="PLTE"||t=="tRNS"||t=="gAMA"||t=="sRGB"||t=="cHRM"))shared.Add(new KeyValuePair<string,byte[]>(t,d));break;
    }
   }
   if(cur!=null)all.Add(cur);if(head==null||all.Count!=declared)throw new InvalidDataException("Frame mismatch");
   using(var canvas=new Bitmap(width,height,PixelFormat.Format32bppPArgb)){
    foreach(var f in all){
     Bitmap previous=f.Dispose==2?new Bitmap(canvas):null;
     using(var part=Decode(f,head,shared,sig))using(var g=Graphics.FromImage(canvas)){g.CompositingMode=f.Blend==0?CompositingMode.SourceCopy:CompositingMode.SourceOver;g.DrawImageUnscaled(part,f.X,f.Y);}
     var mask=new Bitmap(width,height,PixelFormat.Format32bppPArgb);
     for(int y=0;y<height;y++)for(int x=0;x<width;x++){byte a=canvas.GetPixel(x,y).A;mask.SetPixel(x,y,Color.FromArgb(a,77,107,254));}
     frames.Add(mask);delays.Add(f.Delay);duration+=f.Delay;
     if(f.Dispose==1){using(var g=Graphics.FromImage(canvas)){g.CompositingMode=CompositingMode.SourceCopy;using(var brush=new SolidBrush(Color.Transparent))g.FillRectangle(brush,f.X,f.Y,f.W,f.H);}}
     else if(f.Dispose==2&&previous!=null){using(var g=Graphics.FromImage(canvas)){g.CompositingMode=CompositingMode.SourceCopy;g.DrawImageUnscaled(previous,0,0);}}
     if(previous!=null)previous.Dispose();
    }
   }
  }
  public Bitmap At(long ms){if(frames.Count==0)return null;int t=(int)(Math.Max(0,ms)%Math.Max(1,duration));for(int i=0;i<frames.Count;i++){if(t<delays[i])return frames[i];t-=delays[i];}return frames[0];}
  public void Dispose(){foreach(var f in frames)f.Dispose();frames.Clear();}
 }
}
