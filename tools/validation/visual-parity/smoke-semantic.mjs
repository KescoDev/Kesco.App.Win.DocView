import fs from 'node:fs';
import path from 'node:path';
import {PNG} from 'pngjs';
import {compare} from './compare.mjs';

const [output]=process.argv.slice(2);
if(!output||!path.isAbsolute(output)||fs.existsSync(output))throw Error('New absolute semantic-smoke output required');
fs.mkdirSync(output);
const results=[];
function input(name,legacy,shift=0,change={}){
  const directory=path.join(output,name);fs.mkdirSync(directory);
  const image=new PNG({width:160,height:100});image.data.fill(255);
  for(let y=30;y<60;y++)for(let x=25+shift;x<85+shift;x++){const i=(y*160+x)*4;image.data[i]=70;image.data[i+1]=130;image.data[i+2]=180;}
  fs.writeFileSync(path.join(directory,'client.png'),PNG.sync.write(image));
  let nodes=[{AutomationId:legacy?'legacy.btnOK':'Save.New.Accept',Name:'Сохранить',ControlType:'Button',Enabled:true,Offscreen:false,BoundsPx:{X:25+shift,Y:30,Width:60,Height:30}},
    {AutomationId:legacy?'legacy.btnCancel':'Save.New.Cancel',Name:'Отмена',ControlType:'Button',Enabled:true,Offscreen:false,BoundsPx:{X:100,Y:30,Width:40,Height:30}}];
  if(change.missing)nodes=nodes.slice(1);
  if(change.ambiguous)nodes.push({...nodes[0]});
  if(change.disabled)nodes[0].Enabled=false;
  const passport={MockComparatorInput:!change.unknownDpi,AuthoredCoordinateDpi:96,PhysicalMonitorDpi:null,PhysicalMonitorDpiStatus:'UNKNOWN',TargetWindowDpi:legacy?96:120,
    ClientPx:{Width:160,Height:100},Provenance:'Authored semantic comparator test inputs; not legacy/product screenshots',Nodes:nodes};
  fs.writeFileSync(path.join(directory,'passport.json'),JSON.stringify(passport,null,2));return directory;
}
const legacy=input('legacy-authored',true),actual=input('wpf-authored',false),shifted=input('wpf-shifted',false,6);
const mapping={SchemaVersion:1,Purpose:'AuthoredSemanticSmoke',Status:'AUTHORED_SEMANTIC_SMOKE',Provenance:{Reference:'Authored test fixture legacy-shaped selectors',Actual:'Authored test fixture WPF-shaped selectors',Mapping:'Controlled comparator smoke only; not a real search/save passport',ReviewedBy:'QA smoke source'},
  Elements:[{SemanticId:'save.accept',Reference:{Name:'Сохранить',ControlType:'Button'},Actual:{AutomationId:'Save.New.Accept',ControlType:'Button'},Required:true}]};
function mapFile(name,value){const file=path.join(output,name+'.json');fs.writeFileSync(file,JSON.stringify(value,null,2));return file;}
const map=mapFile('authored-semantic-map',mapping);
const same=compare(legacy,actual,path.join(output,'same-report'),map);
results.push({case:'DifferentTechnicalIdsExactSemanticMapping',passed:same.identical&&same.authoredSemanticSmokePassed&&!same.runtimeComparisonPassed&&same.changedPixels===0&&same.elements[0].deltaDip.X===0});
results.push({case:'UnknownFontsExplicit',passed:same.elements[0].facts.FontFamily.status==='UNSUPPORTED_BOTH'&&same.elements[0].facts.FontSizeDip.status==='UNSUPPORTED_BOTH'});
results.push({case:'UnmappedActionableListedNotTreeFailure',passed:same.semanticMapping.unmappedActionable.reference.length===1&&same.semanticMapping.unmappedActionable.actual.length===1&&same.comparisonPassed});
const different=compare(legacy,shifted,path.join(output,'shifted-report'),map);
results.push({case:'ControlledSixDipShiftDetected',passed:!different.comparisonPassed&&different.changedPixels>0&&different.elements[0].geometryChanged&&different.elements[0].deltaDip.X===6});
function refused(name,reference,subject,mappingPath,expected){let failure=null;try{compare(reference,subject,path.join(output,name+'-report'),mappingPath);}catch(error){failure=error.message;}results.push({case:name,passed:!!failure&&failure.includes(expected),failure});}
refused('MissingSelector',legacy,input('missing',false,0,{missing:true}),map,'matched0');
refused('AmbiguousSelector',legacy,input('ambiguous',false,0,{ambiguous:true}),map,'matched2');
refused('DuplicateSemanticId',legacy,actual,mapFile('duplicate-id',{...mapping,Elements:[...mapping.Elements,...mapping.Elements]}),'Unique semantic IDs');
refused('UnknownPhysicalDpi',input('unknown-reference',true,0,{unknownDpi:true}),input('unknown-actual',false,0,{unknownDpi:true}),map,'Independent confirmed physical');
refused('MissingProvenance',legacy,actual,mapFile('missing-provenance',{...mapping,Provenance:{}}),'provenance required');
refused('SourceCandidateCannotBecomeActualPass',legacy,actual,mapFile('source-candidate',{...mapping,Purpose:'LegacyWpfRuntimeComparison',Status:'SOURCE_CANDIDATE_NEEDS_RUNTIME_BINDING'}),'SOURCE_CANDIDATE_NEEDS_RUNTIME_BINDING');
refused('AuthoredCannotClaimRuntimeConfirmation',legacy,actual,mapFile('false-runtime-confirmed',{...mapping,Purpose:'LegacyWpfRuntimeComparison',Status:'RUNTIME_CONFIRMED'}),'Authored input cannot');
const disabled=compare(legacy,input('disabled',false,0,{disabled:true}),path.join(output,'disabled-report'),map);
results.push({case:'MeasuredEnabledFactComparedIndependently',passed:!disabled.comparisonPassed&&disabled.changedPixels===0&&disabled.elements[0].facts.Enabled.status==='MEASURED_DIFFERENT'});
const receipt={passed:results.every(r=>r.passed),cases:results,MockComparatorInput:true,ActualLegacyBaseline:false,ActualProductScreenshot:false,RuntimeConfirmedMapping:false,FullVisualAcceptance:false};
fs.writeFileSync(path.join(output,'semantic-smoke.json'),JSON.stringify(receipt,null,2));console.log(JSON.stringify(receipt));if(!receipt.passed)process.exitCode=1;
