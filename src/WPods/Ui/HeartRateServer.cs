using System.Net;
using System.Net.Sockets;
using System.Text;
using WPods.Core;

namespace WPods.Ui;

/// <summary>
/// Tiny localhost-only HTTP server that serves the live heart-rate dashboard and its JSON feed.
/// Uses a raw TCP socket bound to 127.0.0.1 so it needs neither elevation nor a URL ACL.
/// </summary>
internal sealed class HeartRateServer : IDisposable
{
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public int Port { get; private set; }

    public bool IsRunning => _listener is not null;

    public string Url => $"http://127.0.0.1:{Port}/";

    public bool Start()
    {
        if (_listener is not null)
        {
            return true;
        }
        for (int port = 5180; port < 5190; port++)
        {
            try
            {
                var listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
                _listener = listener;
                Port = port;
                HeartRateLive.SeedFromLog();
                _cts = new CancellationTokenSource();
                _loop = Task.Run(() => LoopAsync(listener, _cts.Token));
                Log.Info("hr", $"dashboard listening on http://127.0.0.1:{port}/");
                return true;
            }
            catch (SocketException)
            {
                // Port busy: try the next one.
            }
            catch (Exception e)
            {
                Log.Error("hr", "dashboard server failed to start", e);
                return false;
            }
        }
        return false;
    }

    private async Task LoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                return;
            }
            _ = Task.Run(() => Handle(client), ct);
        }
    }

    private static async Task Handle(TcpClient client)
    {
        using (client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                string? requestLine = await reader.ReadLineAsync().ConfigureAwait(false);
                string path = "/";
                if (requestLine is not null)
                {
                    string[] parts = requestLine.Split(' ');
                    if (parts.Length >= 2)
                    {
                        path = parts[1];
                    }
                }
                // Drain the headers.
                while (await reader.ReadLineAsync().ConfigureAwait(false) is { Length: > 0 })
                {
                }
                if (path.StartsWith("/api/state", StringComparison.Ordinal))
                {
                    await WriteAsync(stream, "application/json; charset=utf-8", HeartRateLive.SnapshotJson()).ConfigureAwait(false);
                }
                else
                {
                    await WriteAsync(stream, "text/html; charset=utf-8", DashboardHtml).ConfigureAwait(false);
                }
            }
            catch (Exception e)
            {
                Log.Error("hr", "dashboard request failed", e);
            }
        }
    }

    private static async Task WriteAsync(NetworkStream stream, string contentType, string body)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(body);
        string header =
            "HTTP/1.1 200 OK\r\n" +
            $"Content-Type: {contentType}\r\n" +
            $"Content-Length: {bytes.Length}\r\n" +
            "Cache-Control: no-store\r\n" +
            "Connection: close\r\n\r\n";
        byte[] head = Encoding.ASCII.GetBytes(header);
        await stream.WriteAsync(head).ConfigureAwait(false);
        await stream.WriteAsync(bytes).ConfigureAwait(false);
        await stream.FlushAsync().ConfigureAwait(false);
    }

    public void Dispose()
    {
        try
        {
            _cts?.Cancel();
            _listener?.Stop();
            _loop?.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // Shutting down.
        }
        _listener = null;
        _cts?.Dispose();
    }

    private const string DashboardHtml = """
<!DOCTYPE html><html lang="es"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>WPods Heart Rate</title>
<style>
:root{--bg:#0f1115;--card:#1a1d24;--line:#2a2d34;--text:#e8e8e8;--muted:#8b909a;--accent:#5aa9ff;--hot:#ff5a6e;color-scheme:dark}
*{box-sizing:border-box}
body{margin:0;padding:24px;background:var(--bg);color:var(--text);font-family:'Segoe UI',system-ui,sans-serif}
h1{font-size:18px;font-weight:600;margin:0 0 20px;display:flex;align-items:center;gap:10px}
.dot{width:8px;height:8px;border-radius:50%;background:var(--muted);transition:background .3s}
.dot.live{background:#3ddc84;box-shadow:0 0 0 0 rgba(61,220,132,.6);animation:pulse 1.6s infinite}
@keyframes pulse{0%{box-shadow:0 0 0 0 rgba(61,220,132,.5)}70%{box-shadow:0 0 0 10px rgba(61,220,132,0)}100%{box-shadow:0 0 0 0 rgba(61,220,132,0)}}
.grid{display:grid;grid-template-columns:280px 1fr;gap:20px;align-items:start}
.card{background:var(--card);border-radius:14px;padding:20px;box-shadow:0 6px 24px rgba(0,0,0,.25)}
.bpm{font-size:76px;font-weight:700;line-height:1;font-variant-numeric:tabular-nums;transition:color .3s}
.bpm.beat{animation:beat .9s ease-in-out infinite}
@keyframes beat{0%,100%{transform:scale(1)}12%{transform:scale(1.04)}24%{transform:scale(1)}36%{transform:scale(1.025)}48%{transform:scale(1)}}
.bpm.low{color:#5aa9ff}.bpm.normal{color:#3ddc84}.bpm.high{color:#ffb02e}.bpm.peak{color:#ff5a6e}
.unit{font-size:16px;color:var(--muted);margin-left:6px}
.zone{display:inline-block;margin-top:10px;padding:4px 12px;border-radius:999px;background:#242833;color:var(--muted);font-size:12px;font-weight:600}
.heart{width:22px;height:22px;color:var(--hot);animation:beat 0.9s ease-in-out infinite}
.stats{display:grid;grid-template-columns:repeat(3,1fr);gap:10px;margin-top:18px}
.stat{background:#14171d;border:1px solid var(--line);border-radius:10px;padding:10px 12px}
.stat span{display:block;font-size:11px;color:var(--muted)}
.stat b{font-size:18px;font-variant-numeric:tabular-nums}
canvas{background:var(--card);border-radius:14px;width:100%;height:380px;display:block}
.tip{position:fixed;padding:8px 12px;background:#1a1d24;border:1px solid #444;border-radius:8px;display:none;pointer-events:none;font-size:13px;box-shadow:0 4px 12px rgba(0,0,0,.4)}
.foot{margin-top:14px;color:var(--muted);font-size:12px}
@media(max-width:820px){.grid{grid-template-columns:1fr}}
</style></head><body>
<h1><span class="dot" id="dot"></span> WPods · Ritmo cardíaco</h1>
<div class="grid">
  <div class="card">
    <svg class="heart" viewBox="0 0 24 24" fill="currentColor"><path d="M12 21s-7.5-4.7-9.6-9A5.4 5.4 0 0 1 12 6.6 5.4 5.4 0 0 1 21.6 12C19.5 16.3 12 21 12 21z"/></svg>
    <div><span class="bpm" id="bpm">--</span><span class="unit">lpm</span></div>
    <div class="zone" id="zone">Sin datos</div>
    <div class="stats">
      <div class="stat"><span>Mín</span><b id="min">—</b></div>
      <div class="stat"><span>Media</span><b id="avg">—</b></div>
      <div class="stat"><span>Máx</span><b id="max">—</b></div>
    </div>
  </div>
  <div>
    <canvas id="c"></canvas>
    <div class="foot" id="foot">Esperando datos…</div>
  </div>
</div>
<div class="tip" id="tip"></div>
<script>
let pts=[];
const $=id=>document.getElementById(id);
const c=$('c'),ctx=c.getContext('2d');
function zoneOf(b){return b<50?['Muy bajo','low']:b<60?['Reposo','low']:b<100?['Normal','normal']:b<140?['Actividad','high']:['Alto','peak'];}
const ZC={low:'#5aa9ff',normal:'#3ddc84',high:'#ffb02e',peak:'#ff5a6e'};
function colorOf(v){return ZC[zoneOf(v)[1]];}
function draw(){
 const dpr=devicePixelRatio||1,w=c.clientWidth||900,h=380;
 c.width=w*dpr;c.height=h*dpr;ctx.setTransform(dpr,0,0,dpr,0,0);ctx.clearRect(0,0,w,h);
 if(pts.length<2)return;
 const bs=pts.map(p=>p.bpm),min=Math.min(...bs),max=Math.max(...bs),lo=min-4,hi=max+4,span=hi-lo||1,pad={l:44,r:16,t:16,b:28},W=w-pad.l-pad.r,H=h-pad.t-pad.b;
 ctx.strokeStyle='#2a2d34';ctx.fillStyle='#8b909a';ctx.font='11px sans-serif';
 for(let i=0;i<=4;i++){const y=pad.t+H*i/4;ctx.beginPath();ctx.moveTo(pad.l,y);ctx.lineTo(pad.l+W,y);ctx.stroke();ctx.fillText(Math.round(hi-span*i/4),8,y+4);}
 const sm=4,smv=[];for(let i=0;i<bs.length;i++){let s=0,n=0;for(let j=Math.max(0,i-sm);j<=Math.min(bs.length-1,i+sm);j++){s+=bs[j];n++;}smv.push(s/n);}
 const X=i=>pad.l+i*W/(smv.length-1||1),Y=v=>pad.t+H-(v-lo)/span*H;
 // Filled area in the current zone's color.
 const accent=colorOf(smv[smv.length-1]);
 ctx.beginPath();smv.forEach((v,i)=>i?ctx.lineTo(X(i),Y(v)):ctx.moveTo(X(i),Y(v)));
 ctx.lineTo(X(smv.length-1),pad.t+H);ctx.lineTo(X(0),pad.t+H);ctx.closePath();
 const g=ctx.createLinearGradient(0,0,0,h);g.addColorStop(0,accent+'59');g.addColorStop(1,accent+'00');ctx.fillStyle=g;ctx.fill();
 // Line segmented by zone color, so the color follows the reading.
 ctx.lineWidth=2.5;ctx.lineJoin='round';ctx.lineCap='round';
 for(let i=1;i<smv.length;i++){ctx.beginPath();ctx.moveTo(X(i-1),Y(smv[i-1]));ctx.lineTo(X(i),Y(smv[i]));ctx.strokeStyle=colorOf(smv[i]);ctx.stroke();}
 ctx.beginPath();ctx.arc(X(smv.length-1),Y(smv[smv.length-1]),4,0,7);ctx.fillStyle=accent;ctx.fill();
}
addEventListener('resize',draw);
c.addEventListener('mousemove',e=>{const r=c.getBoundingClientRect(),mx=e.clientX-r.left,pad=44,W=c.clientWidth-pad-16,i=Math.round((mx-pad)/W*(pts.length-1));if(i<0||i>=pts.length){$('tip').style.display='none';return;}$('tip').style.display='block';$('tip').style.left=(e.clientX+12)+'px';$('tip').style.top=(e.clientY+12)+'px';$('tip').innerHTML='<b>'+pts[i].bpm+' lpm</b><br>'+new Date(pts[i].ts).toLocaleTimeString();});
c.addEventListener('mouseleave',()=>$('tip').style.display='none');
async function tick(){
 try{
  const r=await fetch('/api/state',{cache:'no-store'});const s=await r.json();
  pts=s.readings||[];
  const live=s.status==='streaming';
  $('dot').classList.toggle('live',live);
  if(pts.length){
   const bs=pts.map(p=>p.bpm),last=bs[bs.length-1],[zn,cls]=zoneOf(last);
   const bpm=$('bpm');bpm.textContent=last;bpm.className='bpm '+cls+(live?' beat':'');
   $('zone').textContent=zn;
   $('min').textContent=Math.min(...bs);$('avg').textContent=Math.round(bs.reduce((a,b)=>a+b,0)/bs.length);$('max').textContent=Math.max(...bs);
   $('foot').textContent=pts.length+' lecturas · actualizado '+new Date().toLocaleTimeString();
  }else{$('bpm').textContent='--';$('zone').textContent=s.status==='off'?'Desactivado':'Sin datos';}
  draw();
 }catch(e){$('dot').classList.remove('live');$('foot').textContent='Sin conexión con WPods';}
}
tick();setInterval(tick,1000);
</script></body></html>
""";
}
