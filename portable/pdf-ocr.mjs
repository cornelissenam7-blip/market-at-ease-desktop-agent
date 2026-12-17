import fs from "node:fs/promises";
import path from "node:path";
import os from "node:os";
import { execFile } from "node:child_process";
import { fileURLToPath } from "node:url";
import { promisify } from "node:util";
const run=promisify(execFile);
let tesseractLanguages;
async function localLanguages(){
  if(!tesseractLanguages){
    tesseractLanguages=run("tesseract",["--list-langs"],{timeout:5000,maxBuffer:100000})
      .then(({stdout,stderr})=>(stdout+"\n"+stderr).split(/\r?\n/).map(s=>s.trim()).filter(s=>s==="nld"||s==="eng").join("+"))
      .catch(()=>"");
  }
  return tesseractLanguages;
}

export async function recognizePage(page,signal){
  signal?.throwIfAborted();
  let canvasModule;
  try{canvasModule=await import("@napi-rs/canvas");}catch{return "";}
  const base=page.getViewport({scale:1});
  const viewport=page.getViewport({scale:Math.min(2.5,3900/Math.max(base.width,base.height))});
  const canvas=canvasModule.createCanvas(Math.ceil(viewport.width),Math.ceil(viewport.height));
  const context=canvas.getContext("2d");
  const render=page.render({canvasContext:context,canvas,viewport,background:"white"});
  const cancel=()=>render.cancel();
  signal?.addEventListener("abort",cancel,{once:true});
  try{await render.promise;}finally{signal?.removeEventListener("abort",cancel);}
  const temp=await fs.mkdtemp(path.join(os.tmpdir(),"mae-ocr-"));
  try{
    const image=path.join(temp,"page.png");
    await fs.writeFile(image,canvas.toBuffer("image/png"),{mode:0o600});
    const options={timeout:60000,maxBuffer:2*1024*1024,signal,windowsHide:true};
    if(process.platform==="darwin"){
      try{
        const script=fileURLToPath(new URL("macos-ocr.swift",import.meta.url));
        const result=await run("swift",[script,image],options);
        if(result.stdout.trim())return result.stdout.trim();
      }catch(error){if(signal?.aborted)throw error;if(process.env.MAE_OCR_DEBUG==="1")console.error("Native macOS OCR:",error.message);}
    }
    const langs=await localLanguages();
    if(process.env.MAE_OCR_DEBUG==="1")console.error("OCR engine:",process.platform,langs||"Windows OCR or unavailable");
    if(langs){
      try{
        const initial=await run("tesseract",[image,"stdout","-l",langs,"--dpi","300","--psm","3"],options);
        if(initial.stdout.trim())return initial.stdout.trim();
        // Sparse scans with large blank margins sometimes need a tighter image crop.
        const pixels=context.getImageData(0,0,canvas.width,canvas.height).data;
        let left=canvas.width,top=canvas.height,right=-1,bottom=-1;
        for(let y=0;y<canvas.height;y++)for(let x=0;x<canvas.width;x++){
          const i=(y*canvas.width+x)*4;
          if(pixels[i+3]>128&&Math.min(pixels[i],pixels[i+1],pixels[i+2])<150){left=Math.min(left,x);right=Math.max(right,x);top=Math.min(top,y);bottom=Math.max(bottom,y);}
        }
        if(right<left||bottom<top)return "";
        const margin=30,w=right-left+1,h=bottom-top+1;
        const cropped=canvasModule.createCanvas(w+margin*2,h+margin*2);
        const croppedContext=cropped.getContext("2d");
        croppedContext.fillStyle="white";croppedContext.fillRect(0,0,cropped.width,cropped.height);
        croppedContext.drawImage(canvas,left,top,w,h,margin,margin,w,h);
        await fs.writeFile(image,cropped.toBuffer("image/png"),{mode:0o600});
        for(const mode of ["6","11"]){
          const result=await run("tesseract",[image,"stdout","-l",langs,"--dpi","300","--psm",mode],options);
          if(result.stdout.trim())return result.stdout.trim();
        }
        if(process.env.MAE_OCR_DEBUG==="1")console.error("Local Tesseract returned no text; ink bounds:",w,h,"languages:",langs,initial.stderr);
      }
      catch(error){if(signal?.aborted)throw error;if(process.env.MAE_OCR_DEBUG==="1")console.error("Local Tesseract:",error.message);}
    }
    if(process.platform==="win32"){
      try{
        const script=await fs.readFile(new URL("windows-ocr.ps1",import.meta.url),"utf8");
        return (await run("powershell.exe",["-NoProfile","-NonInteractive","-Command",script],{...options,env:{...process.env,MAE_OCR_IMAGE:image}})).stdout.trim();
      }catch(error){if(signal?.aborted)throw error;}
    }
    return "";
  }finally{await fs.rm(temp,{recursive:true,force:true});}
}
