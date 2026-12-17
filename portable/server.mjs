import http from "node:http";
import fs from "node:fs/promises";
import path from "node:path";
import os from "node:os";
import { randomBytes } from "node:crypto";
import { parseCommand,search,loadSettings,saveSettings,transcribe,openLocation } from "./core.mjs";

const key=randomBytes(24).toString("hex");
let settings=await loadSettings(),lastResults=[],active=null;
const html=(await fs.readFile(new URL("index.html",import.meta.url),"utf8")).replace("__SESSION_KEY__",key);
async function readBody(req,limit=5000000){
  const parts=[];let size=0;
  for await(const part of req){size+=part.length;if(size>limit)throw new Error("Opname of bericht te groot.");parts.push(part);}
  return Buffer.concat(parts);
}
function json(res,status,data){res.writeHead(status,{"Content-Type":"application/json","Cache-Control":"no-store"});res.end(JSON.stringify(data));}
const server=http.createServer(async(req,res)=>{
  try{
    const localHost="127.0.0.1:"+server.address().port;
    if(req.headers.host!==localHost){json(res,403,{error:"Ongeldige verbinding"});return;}
    if(req.method==="GET"&&req.url==="/"){res.writeHead(200,{"Content-Type":"text/html; charset=utf-8","Cache-Control":"no-store","Content-Security-Policy":"default-src 'self'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'"});res.end(html);return;}
    if(req.headers["x-mae-session"]!==key|| (req.headers.origin && req.headers.origin!=="http://"+localHost)){json(res,403,{error:"Ongeldige sessie"});return;}
    if(req.method==="GET"&&req.url==="/settings"){json(res,200,{...settings,home:os.homedir()});return;}
    if(req.method!=="POST"){json(res,404,{error:"Niet gevonden"});return;}
    if(req.url==="/voice"){
      if(active){json(res,409,{error:"Er wordt nog gezocht."});return;}
      const audio=await readBody(req,4000000);const text=await transcribe(audio,req.headers["x-language"],settings);
      json(res,200,{text});return;
    }
    const body=JSON.parse((await readBody(req,100000)).toString("utf8")||"{}");
    if(req.url==="/settings"){
      if(active){json(res,409,{error:"Stop eerst de zoekopdracht."});return;}
      const roots=[];
      for(const candidate of body.roots||[]){
        if(typeof candidate!=="string"||!path.isAbsolute(candidate))continue;
        const full=await fs.realpath(candidate);if((await fs.stat(full)).isDirectory()&&!roots.includes(full))roots.push(full);
      }
      settings={roots,whisperBin:String(body.whisperBin||""),whisperModel:String(body.whisperModel||"")};
      await saveSettings(settings);json(res,200,settings);return;
    }
    if(req.url==="/stop"){active?.abort();json(res,200,{ok:true});return;}
    if(req.url==="/search"){
      if(active){json(res,409,{error:"Er wordt nog gezocht."});return;}
      const request=parseCommand(String(body.command||""));
      if(!request){json(res,400,{error:"Gebruik een voorbeeldopdracht voor mappen of bestanden."});return;}
      if(!settings.roots.length){json(res,400,{error:"Voeg eerst je eigen zoekmappen toe."});return;}
      active=new AbortController();
      try{const result=await search(settings.roots,request,active.signal);lastResults=result.results;json(res,200,result);}
      finally{active=null;}
      return;
    }
    if(req.url==="/open"){
      if(!Number.isInteger(body.index)||!lastResults[body.index]){json(res,400,{error:"Kies een geldig zoekresultaat."});return;}
      openLocation(lastResults[body.index]);json(res,200,{ok:true});return;
    }
    json(res,404,{error:"Niet gevonden"});
  }catch(error){json(res,400,{error:error.name==="AbortError"?"Zoekopdracht gestopt.":error.message});}
});
server.listen(0,"127.0.0.1",()=>console.log("Market At Ease: http://127.0.0.1:"+server.address().port));
