using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using DrawBody.Prototype;
using UnityEditor;
using UnityEngine;
namespace DrawBody.EditorTools
{
    public static class DirectTcpBatchRegression
    {
        const BindingFlags F=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static int checks;
        public static void Run()
        {
            UnityEngine.Profiling.Profiler.enabled=false;
            var driver=typeof(Editor).Assembly.GetType("UnityEditorInternal.ProfilerDriver");driver.GetProperty("enabled",F)?.SetValue(null,false);
            var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;listener.Stop();
            var host=Make(port);var clients=new List<IOnlineBackend>();var received=new List<List<string>>();
            try
            {
                host.Initialize();host.Login();host.CreateRoom("BATCH CHECK",4,false);
                for(int i=0;i<3;i++){var c=Make(port);var messages=new List<string>();received.Add(messages);c.GimmickDataReceived+=d=>messages.Add(d.Json);clients.Add(c);c.Initialize();c.Login();c.JoinRoom("127.0.0.1:"+port);}
                Wait(host,clients,()=>host.CurrentLobby?.Players?.Length==4 && clients.TrueForAll(c=>c.CurrentLobby?.Players?.Length==4));
                Flush(host);Wait(host,clients,()=>clients.TrueForAll(c=>c.CurrentLobby.Players.Length==4));
                ResetCounters();
                for(int i=0;i<50;i++)host.SendGimmickData(Message("{\"index\":"+i+"}"));
                Check(Writes()==0,"small broadcasts wait for a bounded frame flush");
                CheckBuffers(host);
                Flush(host);
                Wait(host,clients,()=>received.TrueForAll(list=>list.Count==50));
                Check(Writes()==3,"50 broadcasts to three peers use three socket writes instead of 150");
                for(int p=0;p<3;p++)for(int i=0;i<50;i++)Check(received[p][i]=="{\"index\":"+i+"}","message order/payload preserved");
                string large=new string('x',70000);
                host.SendGimmickData(Message("before-large"));host.SendGimmickData(Message(large));host.SendGimmickData(Message("after-large"));Flush(host);
                Wait(host,clients,()=>received.TrueForAll(list=>list.Count==53));
                foreach(var list in received)Check(list[50]=="before-large" && list[51]==large && list[52]=="after-large","large-message boundary preserves order");
                CheckBuffers(host);
                host.StartGame("10-1");Flush(host);
                Wait(host,clients,()=>clients.TrueForAll(c=>c.State==OnlineConnectionState.Playing));
                clients[0].LeaveLobby();
                Wait(host,clients,()=>host.CurrentLobby.Players.Length==3 && clients[1].CurrentLobby.Players.Length==3 && clients[2].CurrentLobby.Players.Length==3);
                Check(((IList)host.GetType().GetField("peers",F).GetValue(host)).Count==2,"disconnect removes peer and its queued buffer");
                var late=Make(port);var lateMessages=new List<string>();late.GimmickDataReceived+=d=>lateMessages.Add(d.Json);clients.Add(late);late.Initialize();late.Login();late.JoinRoom("127.0.0.1:"+port);
                Wait(host,clients,()=>host.CurrentLobby.Players.Length==4 && late.State==OnlineConnectionState.Playing);
                host.SendGimmickData(Message("late-snapshot"));Flush(host);
                Wait(host,clients,()=>lateMessages.Count==1);
                Check(late.CurrentLobby.StageId=="10-1" && lateMessages[0]=="late-snapshot","late join receives lobby/start before subsequent snapshot");
                host.Shutdown();
                Wait(host, clients, () => clients.GetRange(1, 3).TrueForAll(
                    client => client.State == OnlineConnectionState.Error && client.CurrentLobby == null));
                Check(late.CurrentLobby == null, "host disconnect clears the active lobby, including for a late joiner");
                Debug.Log("[TCP BATCH] PASS "+checks+" assertions; 150 small writes reduced to 3 without protocol changes");
            }
            finally{foreach(var c in clients)c.Shutdown();host.Shutdown();}
        }
        static IOnlineBackend Make(int port)=>(IOnlineBackend)Activator.CreateInstance(typeof(OnlineManager).Assembly.GetType("DrawBody.Prototype.DirectTcpOnlineBackend"),new object[]{port});
        static OnlineGimmickData Message(string json)=>new OnlineGimmickData{ObjectId="batch-check",Kind="batch-check",Json=json};
        static void Flush(IOnlineBackend host)=>host.GetType().GetMethod("FlushOutgoingBroadcasts",F).Invoke(host,null);
        static void Wait(IOnlineBackend host,List<IOnlineBackend> clients,Func<bool> predicate)
        {
            var end=DateTime.UtcNow.AddSeconds(5);
            while(DateTime.UtcNow<end){host.Tick();foreach(var c in clients)c.Tick();if(predicate())return;Thread.Sleep(1);}
            throw new Exception("TCP batch regression timeout");
        }
        static Type Counters=>typeof(OnlineManager).Assembly.GetType("DrawBody.Prototype.BoundedFrameTimings");
        static void ResetCounters()=>Counters.GetMethod("Reset",F).Invoke(null,null);
        static long Writes(){foreach(object metric in (Array)Counters.GetMethod("Export",F).Invoke(null,null)){var t=metric.GetType();if((string)t.GetField("name",F).GetValue(metric)=="TcpWrite")return (long)t.GetField("calls",F).GetValue(metric);}return -1;}
        static void CheckBuffers(IOnlineBackend host)
        {foreach(object peer in (IList)host.GetType().GetField("peers",F).GetValue(host)){var stream=(MemoryStream)peer.GetType().GetField("Pending",F).GetValue(peer);Check(stream==null || stream.Capacity<=65536,"per-peer buffer is at most 64 KiB");}}
        static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    }
}
