using System;
using System.Diagnostics;
using System.Threading;
namespace DrawBody.Prototype
{
    // Explicit test flag only. Fixed-size counters; no profiler stream, per-frame
    // objects, sample trees, or automatic Editor playback.
    internal static class BoundedFrameTimings
    {
        internal enum Area { EnemyFixed, PlayerFixed, StageUpdate, PlayerSyncUpdate, PlayerContact, GimmickUpdate, GimmickFixed, TransformSend, RaceUpdate, TcpDispatch, TcpBroadcast, TcpWrite, Count }
        [Serializable] internal sealed class Metric { public string name; public long calls; public double totalMs,maxCallMs,maxFrameMs; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static readonly bool Enabled=Array.IndexOf(Environment.GetCommandLineArgs(),"-pico-four-check")>=0;
        private static readonly long[] totals=new long[(int)Area.Count], maxima=new long[(int)Area.Count], calls=new long[(int)Area.Count], frames=new long[(int)Area.Count], frameMaxima=new long[(int)Area.Count];
        private static readonly double TickMs=1000.0/Stopwatch.Frequency;
        internal readonly struct Scope : IDisposable
        {
            private readonly int index;
            private readonly long began;
            internal Scope(Area area){index=Enabled?(int)area:-1;began=Enabled?Stopwatch.GetTimestamp():0;}
            public void Dispose()
            {
                if(index<0)return;
                long ticks=Stopwatch.GetTimestamp()-began;
                Interlocked.Add(ref totals[index],ticks);Interlocked.Add(ref frames[index],ticks);Interlocked.Increment(ref calls[index]);Max(ref maxima[index],ticks);
            }
        }
        private static void Max(ref long field,long value){long old=Interlocked.Read(ref field);while(value>old){long seen=Interlocked.CompareExchange(ref field,value,old);if(seen==old)return;old=seen;}}
        internal static Scope Measure(Area area)=>new Scope(area);
        internal static void EndFrame(){if(!Enabled)return;for(int i=0;i<frames.Length;i++)Max(ref frameMaxima[i],Interlocked.Exchange(ref frames[i],0));}
        internal static void Reset(){for(int i=0;i<totals.Length;i++){Interlocked.Exchange(ref totals[i],0);Interlocked.Exchange(ref maxima[i],0);Interlocked.Exchange(ref calls[i],0);Interlocked.Exchange(ref frames[i],0);Interlocked.Exchange(ref frameMaxima[i],0);}}
        internal static Metric[] Export(){var result=new Metric[totals.Length];for(int i=0;i<result.Length;i++)result[i]=new Metric{name=((Area)i).ToString(),calls=Interlocked.Read(ref calls[i]),totalMs=Interlocked.Read(ref totals[i])*TickMs,maxCallMs=Interlocked.Read(ref maxima[i])*TickMs,maxFrameMs=Interlocked.Read(ref frameMaxima[i])*TickMs};return result;}
#else
        internal readonly struct Scope : IDisposable { public void Dispose(){} }
        internal static Scope Measure(Area area)=>default;
        internal static void EndFrame(){}
        internal static void Reset(){}
        internal static Metric[] Export()=>Array.Empty<Metric>();
#endif
    }
}
