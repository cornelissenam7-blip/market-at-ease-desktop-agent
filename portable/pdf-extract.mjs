import fs from "node:fs/promises";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { createRequire } from "node:module";
import { recognizePage } from "./pdf-ocr.mjs";

const require=createRequire(import.meta.url);
let engine;
function getEngine(){
  if(!engine)engine=import("pdfjs-dist/legacy/build/pdf.mjs");
  return engine;
}

async function* pdfPages(file,signal) {
  signal?.throwIfAborted();
  const {getDocument,VerbosityLevel}=await getEngine();
  const root=path.dirname(require.resolve("pdfjs-dist/package.json"));
  const bytes=new Uint8Array(await fs.readFile(file));
  const task=getDocument({data:bytes,verbosity:VerbosityLevel.ERRORS,isEvalSupported:false,disableFontFace:true,useSystemFonts:false,useWasm:false,standardFontDataUrl:pathToFileURL(path.join(root,"standard_fonts")+path.sep).href,cMapUrl:pathToFileURL(path.join(root,"cmaps")+path.sep).href,cMapPacked:true});
  const abort=()=>{void task.destroy().catch(()=>{});};
  signal?.addEventListener("abort",abort,{once:true});
  try{
    const doc=await task.promise;

    for(let number=1;number<=doc.numPages;number++){
      signal?.throwIfAborted();
      const page=await doc.getPage(number);
      try{
        const content=await page.getTextContent();
        let text=content.items.filter(item=>typeof item.str==="string").map(item=>item.str+(item.hasEOL?"\n":" ")).join("");
        if(text.trim().length<20)text+=" "+await recognizePage(page,signal);
        yield text.replace(/\s+/g," ").trim();
      }finally{page.cleanup();}
    }

  }finally{signal?.removeEventListener("abort",abort);await task.destroy();}
}

export async function pdfText(file,signal){
  const pages=[];
  for await(const text of pdfPages(file,signal))pages.push(text);
  return pages.join(" ").trim();
}

export async function pdfContains(file,query,signal){
  const needle=query.toLocaleLowerCase().replace(/\s+/g," ").trim();
  let tail="";
  for await(const text of pdfPages(file,signal)){
    const combined=(tail+" "+text.toLocaleLowerCase()).trim();
    if(combined.includes(needle))return true;
    tail=combined.slice(-Math.max(1,needle.length-1));
  }
  return false;
}

// Windows uses this local worker to query PDFs without transmitting document text.
if(process.argv[1]&&path.resolve(process.argv[1])===fileURLToPath(import.meta.url)){
  const readline=await import("node:readline");
  const input=readline.createInterface({input:process.stdin,crlfDelay:Infinity});
  for await(const line of input){
    try{const request=JSON.parse(line); const matched=await pdfContains(request.path,request.query);process.stdout.write(JSON.stringify({matched})+"\n");}
    catch(error){process.stdout.write(JSON.stringify({matched:false,error:error.message})+"\n");}
  }
}
