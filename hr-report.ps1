$hrFile = Join-Path $env:LOCALAPPDATA 'WPods\heartrate.jsonl'
if (-not (Test-Path $hrFile)) { throw "No data file: $hrFile" }
$lines = Get-Content $hrFile | Where-Object { $_.Trim() -ne '' }
$dataJson = '[' + ($lines -join ',') + ']'
$out = Join-Path $env:TEMP 'wpods-hr-report.html'
$html = @"
<!DOCTYPE html><html><head><meta charset="utf-8"><title>WPods HR Report</title>
<style>body{font-family:Segoe UI,sans-serif;margin:20px;background:#0f1115;color:#e6e6e6}
h1{margin:0 0 10px} .stats{display:flex;gap:20px;margin:10px 0 20px;flex-wrap:wrap}
.stat{background:#1a1d24;padding:10px 16px;border-radius:8px} .stat b{display:block;font-size:22px}
canvas{background:#1a1d24;border-radius:8px;width:100%;max-width:1100px;height:360px}
table{margin-top:20px;border-collapse:collapse;width:100%;max-width:600px} th,td{padding:6px 10px;border-bottom:1px solid #333;text-align:left}
button{margin:10px 0;padding:8px 14px;background:#2a2f3a;color:#eee;border:none;border-radius:6px;cursor:pointer}
.tip{position:fixed;padding:8px 12px;background:#1a1d24;border:1px solid #444;border-radius:8px;display:none;pointer-events:none;font-size:13px;box-shadow:0 4px 12px rgba(0,0,0,.4)}
</style></head><body>
<h1>Ritmo cardiaco - WPods</h1>
<div class="stats" id="stats"></div>
<canvas id="c" width="1100" height="360"></canvas>
<h2>Zonas</h2><div id="zones"></div>
<div id="tip" class="tip"></div>
<button onclick="exportCsv()">Exportar CSV</button>
<h2>Promedio por dia</h2>
<table id="tbl"><thead><tr><th>Fecha</th><th>Promedio</th><th>Min</th><th>Max</th><th>Lecturas</th></tr></thead><tbody></tbody></table>
<script>
const pts = $dataJson;
const bs = pts.map(p=>p.bpm);
const min=Math.min(...bs), max=Math.max(...bs), avg=(bs.reduce((a,b)=>a+b,0)/bs.length).toFixed(1);
const win=5,roll=[]; for(let i=0;i+win<=bs.length;i++){roll.push(bs.slice(i,i+win).reduce((a,b)=>a+b,0)/win);}
const resting=Math.min(...roll).toFixed(0);
document.getElementById('stats').innerHTML =
  '<div class="stat"><span>Min</span><b>'+min+'</b></div>'+
  '<div class="stat"><span>Max</span><b>'+max+'</b></div>'+
  '<div class="stat"><span>Promedio</span><b>'+avg+'</b></div>'+
  '<div class="stat"><span>Lecturas</span><b>'+pts.length+'</b></div>'+
'<div class="stat"><span>Reposo (est.)</span><b>'+resting+'</b></div>';
const c=document.getElementById('c'),ctx=c.getContext('2d');
const pad={l:50,r:20,t:20,b:40}, W=c.width-pad.l-pad.r, H=c.height-pad.t-pad.b;
ctx.strokeStyle='#333';ctx.lineWidth=1;
for(let i=0;i<=5;i++){const y=pad.t+H*i/5;ctx.beginPath();ctx.moveTo(pad.l,y);ctx.lineTo(pad.l+W,y);ctx.stroke();
ctx.fillStyle='#888';ctx.font='11px sans-serif';ctx.fillText(Math.round(max-(max-min)*i/5),pad.l-35,y+4);}
// raw (hidden by default)
// smoothed (default)
const sm=5,smPts=[];for(let i=0;i<pts.length;i++){let s=0,n=0;for(let j=Math.max(0,i-sm);j<=Math.min(pts.length-1,i+sm);j++){s+=pts[j].bpm;n++;}smPts.push(s/n);}
ctx.strokeStyle='#4af';ctx.lineWidth=2;ctx.beginPath();
smPts.forEach((v,i)=>{const x=pad.l+i*W/(smPts.length-1||1);const y=pad.t+H-(v-min)/(max-min||1)*H;if(i===0)ctx.moveTo(x,y);else ctx.lineTo(x,y);});
ctx.stroke();
function exportCsv(){let csv='timestamp,bpm,confidence\n';pts.forEach(p=>csv+=p.ts+','+p.bpm+','+(p.confidence||'')+'\n');const a=document.createElement('a');a.href='data:text/csv;charset=utf-8,'+encodeURIComponent(csv);a.download='heartrate.csv';a.click();}
const zones={rest:0,fat:0,cardio:0,peak:0};bs.forEach(b=>{if(b<60)zones.rest++;else if(b<70)zones.fat++;else if(b<85)zones.cardio++;else zones.peak++;});
const zt=bs.length,zd=document.getElementById('zones');['rest','fat','cardio','peak'].forEach(k=>{const pct=(zones[k]/zt*100).toFixed(1);zd.innerHTML+='<div style="margin:4px 0">'+k+': '+zones[k]+' ('+pct+'%)<div style="background:#333;height:8px;border-radius:4px"><div style="background:#f44;width:'+pct+'%;height:8px;border-radius:4px"></div></div></div>';});
const days={};
pts.forEach(p=>{const d=p.ts.slice(0,10);(days[d]=days[d]||[]).push(p.bpm);});
const tip=document.getElementById('tip');
c.addEventListener('mousemove',e=>{const r=c.getBoundingClientRect();const mx=e.clientX-r.left;const i=Math.round((mx-pad.l)/W*(pts.length-1));if(i<0||i>=pts.length){tip.style.display='none';return;}tip.style.display='block';tip.style.left=(e.clientX+12)+'px';tip.style.top=(e.clientY+12)+'px';const d=new Date(pts[i].ts);tip.innerHTML='<b>'+pts[i].bpm+' bpm</b><br>'+d.toLocaleString();});
c.addEventListener('mouseleave',()=>tip.style.display='none');
const tbody=document.querySelector('#tbl tbody');
Object.keys(days).sort().forEach(d=>{
  const a=days[d];const av=(a.reduce((x,y)=>x+y,0)/a.length).toFixed(1);
  tbody.innerHTML+='<tr><td>'+d+'</td><td>'+av+'</td><td>'+Math.min(...a)+'</td><td>'+Math.max(...a)+'</td><td>'+a.length+'</td></tr>';
});
</script></body></html>
"@
$enc = New-Object System.Text.UTF8Encoding($true)
[System.IO.File]::WriteAllText($out, $html, $enc)
Start-Process $out
Write-Host "Report: $out"