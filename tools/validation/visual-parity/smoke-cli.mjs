import fs from 'node:fs';
import path from 'node:path';
import {PNG} from 'pngjs';
import {compare} from './compare.mjs';

const [output]=process.argv.slice(2);
if(!output||!path.isAbsolute(output)||fs.existsSync(output))throw Error('New absolute CLI-smoke output required');
fs.mkdirSync(output);
function authored(name,shift){
  const directory=path.join(output,name);fs.mkdirSync(directory);
  const image=new PNG({width:160,height:100});image.data.fill(255);
  for(let y=30;y<60;y++)for(let x=25+shift;x<85+shift;x++){
    const i=(y*160+x)*4;image.data[i]=x===25+shift||x===84+shift||y===30||y===59?0:180;
    image.data[i+1]=image.data[i];image.data[i+2]=image.data[i];
  }
  fs.writeFileSync(path.join(directory,'client.png'),PNG.sync.write(image));
  fs.writeFileSync(path.join(directory,'passport.json'),JSON.stringify({MockComparatorInput:true,AuthoredCoordinateDpi:96,PhysicalMonitorDpi:null,ClientPx:{Width:160,Height:100},
    Provenance:'Authored comparator unit input; not an OS screenshot, product view or legacy baseline',
    Nodes:[{AutomationId:'cli-authored-button',BoundsPx:{X:25+shift,Y:30,Width:60,Height:30}}]},null,2));
  return directory;
}
const baseline=authored('baseline',0),repeat=authored('repeat',0),shifted=authored('shifted',6);
const same=compare(baseline,repeat,path.join(output,'same-report'));
const different=compare(baseline,shifted,path.join(output,'shifted-report'));
const button=different.elements.find(e=>e.id==='cli-authored-button');
const unknown=path.join(output,'unknown-dpi');fs.mkdirSync(unknown);fs.copyFileSync(path.join(baseline,'client.png'),path.join(unknown,'client.png'));
const unknownPassport=JSON.parse(fs.readFileSync(path.join(baseline,'passport.json')));unknownPassport.MockComparatorInput=false;
unknownPassport.PhysicalMonitorDpiStatus='UNKNOWN';unknownPassport.TargetWindowDpi=96;
fs.writeFileSync(path.join(unknown,'passport.json'),JSON.stringify(unknownPassport));
let unknownDpiRejected=false;try{compare(unknown,unknown,path.join(output,'unknown-dpi-report'));}catch(error){unknownDpiRejected=error.message.includes('Independent confirmed physical');}
const passed=same.identical&&same.changedPixels===0&&!different.identical&&different.changedPixels>0&&button.geometryChanged&&button.deltaDip.X===6&&unknownDpiRejected;
const result={passed,identicalPixels:same.changedPixels,shiftedPixels:different.changedPixels,shiftDip:button.deltaDip.X,
  unknownDpiRejected,MockComparatorInput:true,ActualProductView:false,ActualScreenshot:false,DesktopUiaExamined:false,VisualParityAcceptance:false};
fs.writeFileSync(path.join(output,'cli-smoke.json'),JSON.stringify(result,null,2));
console.log(JSON.stringify(result));if(!passed)process.exitCode=1;
