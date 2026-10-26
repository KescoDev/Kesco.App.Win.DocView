import fs from 'node:fs';
import crypto from 'node:crypto';

const selectorKeys=new Set(['AutomationId','Name','ControlType']);
const actionableTypes=new Set(['Button','Edit','ComboBox','CheckBox','RadioButton','ListItem','MenuItem','Hyperlink','DataItem','TreeItem','Slider','ScrollBar','TabItem','SplitButton','Spinner']);
const sha=file=>crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
const text=value=>typeof value==='string'&&value.trim().length>0&&value.length<=2048;

export function readSemanticMapping(file,referencePassportFile,actualPassportFile,reference,actual){
  if(fs.statSync(file).size>65536)throw Error('Semantic mapping exceeds64KiB');
  const mapping=JSON.parse(fs.readFileSync(file));
  if(mapping.SchemaVersion!==1||!['SOURCE_CANDIDATE_NEEDS_RUNTIME_BINDING','RUNTIME_CONFIRMED','AUTHORED_SEMANTIC_SMOKE'].includes(mapping.Status)||
     mapping.Purpose!==(mapping.Status==='AUTHORED_SEMANTIC_SMOKE'?'AuthoredSemanticSmoke':'LegacyWpfRuntimeComparison'))throw Error('Declared semantic mapping schema/status/purpose required');
  const provenance=mapping.Provenance;
  if(!provenance||!['Reference','Actual','Mapping','ReviewedBy'].every(key=>text(provenance[key])))throw Error('Explicit reference/actual/mapping/reviewer provenance required');
  if(mapping.Status==='SOURCE_CANDIDATE_NEEDS_RUNTIME_BINDING')throw Error('SOURCE_CANDIDATE_NEEDS_RUNTIME_BINDING: source control names are not runtime UIA selectors; actual comparison is refused');
  if(mapping.Status==='RUNTIME_CONFIRMED'){
    if(reference.MockComparatorInput===true||actual.MockComparatorInput===true)throw Error('Authored input cannot establish runtime mapping confirmation');
    if(provenance.ReferencePassportSha256!==sha(referencePassportFile)||provenance.ActualPassportSha256!==sha(actualPassportFile))throw Error('Runtime mapping must pin both actual passport SHA256 values');
  }
  if(mapping.Status==='AUTHORED_SEMANTIC_SMOKE'&&(reference.MockComparatorInput!==true||actual.MockComparatorInput!==true))throw Error('Authored semantic smoke requires explicitly authored input passports');
  if(!Array.isArray(mapping.Elements)||mapping.Elements.length===0||mapping.Elements.length>256)throw Error('Bounded nonempty required semantic element list expected');
  const ids=new Set(),usedReference=new Set(),usedActual=new Set();
  function select(nodes,selector,label,used){
    if(!selector||typeof selector!=='object'||Array.isArray(selector)||Object.keys(selector).length===0||
       Object.keys(selector).some(key=>!selectorKeys.has(key))||Object.values(selector).some(value=>!text(value)||value==='<unsupported>'))throw Error('Exact nonempty AutomationId/Name/ControlType selectors only: '+label);
    const matches=nodes.map((node,index)=>({node,index})).filter(({node})=>Object.entries(selector).every(([key,value])=>node[key]===value));
    if(matches.length!==1)throw Error(`Required semantic selector ${label} matched${matches.length}; missing/ambiguous selection is refused`);
    if(used.has(matches[0].index))throw Error('A source node was mapped to multiple semantic elements: '+label);
    used.add(matches[0].index);return matches[0].node;
  }
  const pairs=mapping.Elements.map(entry=>{
    if(!text(entry.SemanticId)||ids.has(entry.SemanticId)||entry.Required===false)throw Error('Unique semantic IDs and required mapped entries expected');
    ids.add(entry.SemanticId);
    return {id:entry.SemanticId,reference:select(reference.Nodes,entry.Reference,entry.SemanticId+'/reference',usedReference),
      actual:select(actual.Nodes,entry.Actual,entry.SemanticId+'/actual',usedActual)};
  });
  const unmapped=(nodes,used)=>nodes.flatMap((node,index)=>!used.has(index)&&actionableTypes.has(node.ControlType)?[{index,AutomationId:node.AutomationId??null,Name:node.Name??null,ControlType:node.ControlType,Enabled:node.Enabled??null,Offscreen:node.Offscreen??null}]:[]);
  return {status:mapping.Status,provenance,sha256:sha(file),pairs,
    unmappedActionable:{reference:unmapped(reference.Nodes,usedReference),actual:unmapped(actual.Nodes,usedActual),policy:'Common actionable UIA control types for review; unmapped nodes do not imply one-to-one technical tree failure'}};
}

export function compareMeasuredFacts(reference,actual){
  const keys=['Name','Enabled','ControlType','Offscreen','FontFamily','FontSizeDip','FontWeight'];
  const known=value=>value!==undefined&&value!==null&&value!=='<unsupported>';
  const normalized=(key,value)=>['Enabled','Offscreen'].includes(key)?value===true||value==='True'||value==='true'?true:value===false||value==='False'||value==='false'?false:value:value;
  return Object.fromEntries(keys.map(key=>{
    const a=reference[key],b=actual[key],ak=known(a),bk=known(b);
    return [key,{status:!ak&&!bk?'UNSUPPORTED_BOTH':!ak?'UNSUPPORTED_REFERENCE':!bk?'UNSUPPORTED_ACTUAL':normalized(key,a)===normalized(key,b)?'MEASURED_EQUAL':'MEASURED_DIFFERENT',reference:ak?a:null,actual:bk?b:null}];
  }));
}
