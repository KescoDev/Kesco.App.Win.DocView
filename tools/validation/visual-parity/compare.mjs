import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import {fileURLToPath} from 'node:url';
import {PNG} from 'pngjs';
import pixelmatch from 'pixelmatch';
import {readSemanticMapping,compareMeasuredFacts} from './semantic-mapping.mjs';

export function compare(referenceDir, actualDir, outputDir, mappingFile=null) {
  if(fs.existsSync(outputDir)&&fs.readdirSync(outputDir).length)throw Error('Fresh report directory required; evidence is not overwritten');
  fs.mkdirSync(outputDir, {recursive:true});
  const read = dir => PNG.sync.read(fs.readFileSync(path.join(dir,'client.png')));
  const a=read(referenceDir), b=read(actualDir);
  if(a.width!==b.width || a.height!==b.height) throw Error('Physical client dimensions differ; resizing is forbidden');
  const policy={threshold:0.1,includeAA:false,geometryToleranceDip:1,masks:[],resampling:false};
  const diff=new PNG({width:a.width,height:a.height}), overlay=new PNG({width:a.width,height:a.height});
  const changed=pixelmatch(a.data,b.data,diff.data,a.width,a.height,policy);
  for(let i=0;i<a.data.length;i+=4){for(let c=0;c<3;c++)overlay.data[i+c]=Math.round((a.data[i+c]+b.data[i+c])/2);overlay.data[i+3]=255;}
  fs.writeFileSync(path.join(outputDir,'diff.png'),PNG.sync.write(diff));
  fs.writeFileSync(path.join(outputDir,'overlay.png'),PNG.sync.write(overlay));
  fs.copyFileSync(path.join(referenceDir,'client.png'),path.join(outputDir,'reference.png'));
  fs.copyFileSync(path.join(actualDir,'client.png'),path.join(outputDir,'actual.png'));
  const pa=JSON.parse(fs.readFileSync(path.join(referenceDir,'passport.json'))),pb=JSON.parse(fs.readFileSync(path.join(actualDir,'passport.json')));
  const authored=pa.MockComparatorInput===true&&pb.MockComparatorInput===true;
  const dpi=p=>authored?p.AuthoredCoordinateDpi:p.PhysicalMonitorDpi;
  if(!authored&&[pa,pb].some(p=>p.PhysicalMonitorDpiStatus!=='CONFIRMED'||!p.PhysicalMonitorDpiEvidence))throw Error('Independent confirmed physical monitor/session DPI required; TargetWindowDpi is not a substitute');
  if(!Number.isFinite(dpi(pa))||dpi(pa)<=0||!Number.isFinite(dpi(pb))||dpi(pb)<=0)throw Error('Positive coordinate DPI required');
  if(pa.ClientPx.Width!==a.width||pa.ClientPx.Height!==a.height||pb.ClientPx.Width!==b.width||pb.ClientPx.Height!==b.height)throw Error('Passport physical client dimensions do not match native PNG');
  if(dpi(pa)!==dpi(pb))throw Error('Physical/explicit authored coordinate DPI differs; no automatic scaling permitted');
  const unique=passport=>{const groups=new Map();for(const n of passport.Nodes){if(!n.AutomationId||n.AutomationId==='<unsupported>')continue;if(groups.has(n.AutomationId))throw Error('Duplicate exact AutomationId in same-view smoke; use explicit unique semantic selectors');groups.set(n.AutomationId,n);}return groups;};
  const mapping=mappingFile?readSemanticMapping(mappingFile,path.join(referenceDir,'passport.json'),path.join(actualDir,'passport.json'),pa,pb):null;
  const ga=mapping?null:unique(pa),gb=mapping?null:unique(pb),scale=dpi(pa)/96;
  const pairs=mapping?mapping.pairs:[...new Set([...ga.keys(),...gb.keys()])].map(id=>({id,reference:ga.get(id),actual:gb.get(id)}));
  const elements=pairs.map(({id,reference:x,actual:y})=>{
    if(!x||!y)return{id,status:!x?'unexpected':'missing'};
    if([x,y].some(n=>!n.BoundsPx||['X','Y','Width','Height'].some(key=>!Number.isFinite(n.BoundsPx[key]))||n.BoundsPx.Width<0||n.BoundsPx.Height<0))throw Error('Measured finite pixel bounds required for '+id);
    const delta=Object.fromEntries(['X','Y','Width','Height'].map(k=>[k,(y.BoundsPx[k]-x.BoundsPx[k])/scale]));
    const geometryChanged=Object.values(delta).some(v=>Math.abs(v)>policy.geometryToleranceDip);
    const r=x.BoundsPx,l=Math.max(0,Math.floor(r.X)),t=Math.max(0,Math.floor(r.Y)),right=Math.min(a.width,Math.ceil(r.X+r.Width)),bottom=Math.min(a.height,Math.ceil(r.Y+r.Height));
    let regionChanged=0;
    if(right>l&&bottom>t){const w=right-l,h=bottom-t,ca=Buffer.alloc(w*h*4),cb=Buffer.alloc(w*h*4);for(let row=0;row<h;row++){a.data.copy(ca,row*w*4,((t+row)*a.width+l)*4,((t+row)*a.width+right)*4);b.data.copy(cb,row*w*4,((t+row)*b.width+l)*4,((t+row)*b.width+right)*4);}regionChanged=pixelmatch(ca,cb,null,w,h,policy);}
    const facts=mapping?compareMeasuredFacts(x,y):null;
    const measuredFactChanged=facts?Object.values(facts).some(f=>f.status==='MEASURED_DIFFERENT'):false;
    return{id,status:geometryChanged||regionChanged||measuredFactChanged?'different':'same',expected:x.BoundsPx,actual:y.BoundsPx,deltaDip:delta,geometryChanged,regionChangedPixels:regionChanged,facts};
  });
  const sha=file=>crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
  const identical=changed===0&&elements.every(e=>e.status==='same');
  const result={tool:'docview-visual-parity-dev',version:'1.1.0',policy,referenceSha256:sha(path.join(referenceDir,'client.png')),actualSha256:sha(path.join(actualDir,'client.png')),width:a.width,height:a.height,physicalDpi:authored?null:dpi(pa),authoredCoordinateDpi:authored?dpi(pa):null,targetWindowDpi:{reference:pa.TargetWindowDpi??null,actual:pb.TargetWindowDpi??null},changedPixels:changed,elements,identical,
    comparisonPassed:identical,runtimeComparisonPassed:identical&&!authored&&mapping?.status==='RUNTIME_CONFIRMED',authoredSemanticSmokePassed:identical&&authored&&mapping?.status==='AUTHORED_SEMANTIC_SMOKE',
    semanticMapping:mapping?{status:mapping.status,provenance:mapping.provenance,sha256:mapping.sha256,unmappedActionable:mapping.unmappedActionable}:'Exact unique AutomationId, same-view smoke only',
    fullVisualAcceptance:false,acceptance:'Diagnostic comparison only; not full legacy visual/behavior acceptance'};
  fs.writeFileSync(path.join(outputDir,'comparison.json'),JSON.stringify(result,null,2));
  const escape=s=>String(s).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
  fs.writeFileSync(path.join(outputDir,'report.html'),`<!doctype html><meta charset="utf-8"><title>DocView visual parity</title><style>body{font:14px Segoe UI;margin:24px}figure{display:inline-block;vertical-align:top}img{max-width:none;border:1px solid #aaa}td,th{border:1px solid #aaa;padding:6px}table{border-collapse:collapse}pre{white-space:pre-wrap}</style><h1>Visual comparison</h1><p>Changed pixels: ${changed}. Native pixels; no resize; no masks. This report requires visual review.</p>${['reference','actual','overlay','diff'].map(n=>`<figure><figcaption>${n}</figcaption><img src="${n}.png"></figure>`).join('')}<table><tr><th>Semantic ID</th><th>Status</th><th>Delta DIP</th><th>Region pixels</th><th>Measured facts / unsupported</th></tr>${elements.map(e=>`<tr><td>${escape(e.id)}</td><td>${e.status}</td><td>${escape(JSON.stringify(e.deltaDip??{}))}</td><td>${e.regionChangedPixels??''}</td><td><pre>${escape(JSON.stringify(e.facts??{},null,2))}</pre></td></tr>`).join('')}</table><pre>${escape(JSON.stringify(result,null,2))}</pre>`);
  return result;
}
if(process.argv[1]&&path.resolve(process.argv[1])===fileURLToPath(import.meta.url)){const result=compare(...process.argv.slice(2));console.log(JSON.stringify({identical:result.identical,changedPixels:result.changedPixels,comparisonPassed:result.comparisonPassed,runtimeComparisonPassed:result.runtimeComparisonPassed}));process.exitCode=result.comparisonPassed?0:1;}
