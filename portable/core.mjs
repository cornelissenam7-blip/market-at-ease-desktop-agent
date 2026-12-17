import fs from "node:fs/promises";
import path from "node:path";
import os from "node:os";
import { spawn } from "node:child_process";
import { promisify } from "node:util";
import { execFile } from "node:child_process";
import { pdfContains } from "./pdf-extract.mjs";

const runFile = promisify(execFile);
export const settingsDir = path.join(process.env.XDG_CONFIG_HOME || (process.platform === "win32" ? process.env.LOCALAPPDATA : process.platform === "darwin" ? path.join(os.homedir(), "Library", "Application Support") : path.join(os.homedir(), ".config")), "MarketAtEase");
const textExtensions = new Set([".txt",".csv",".tsv",".md",".log",".json",".xml",".html",".htm",".rtf",".ini",".yaml",".yml",".cs",".js",".py"]);
const officeExtensions = new Set([".docx",".xlsx",".pptx",".odt",".ods",".odp"]);
const maxBytes = 20 * 1024 * 1024;

export async function loadSettings() {
  try { return JSON.parse(await fs.readFile(path.join(settingsDir, "settings.json"), "utf8")); }
  catch (error) { if(error.code === "ENOENT") return { roots: [] }; throw error; }
}
export async function saveSettings(settings) {
  await fs.mkdir(settingsDir, { recursive: true });
  await fs.writeFile(path.join(settingsDir,"settings.json"), JSON.stringify(settings), { mode: 0o600 });
}

export function parseCommand(command) {
  let value = command.trim().replace(/[.!?]+$/, "");
  const pdf=/^(?:zoek|vind|find|search(?: for)?|toon|show)\s+(?:het |de |the )?pdf(?:-?bestand(?:en)?|\s+bestand(?:en)?|\s+files?|s)?\b/i.test(value);
  if(pdf)value=value.replace(/^(zoek|vind|find|search(?: for)?|toon|show)\s+(?:het |de |the )?pdf(?:-?bestand(?:en)?|\s+bestand(?:en)?|\s+files?|s)?\b/i,"$1 bestanden");
  const content = /^(?:zoek|vind|find|search(?: for)?|toon|show)\s+(?:het |de |the )?(?:bestand(?:en)?|document(?:en)?|files?|documents?)\s+(?:met (?:de )?(?:inhoud|tekst)|waarin|containing|with (?:the )?(?:text|content)|by content)\s+(.+)$/i.exec(value);
  if(content) return { mode: "content", extension:pdf?".pdf":null, query: content[1].trim().replace(/^"|"$/g,"") };
  const file = /^(?:zoek|vind|find|search(?: for)?|toon|show)\s+(?:het |de |the )?(?:bestand(?:en)?|document(?:en)?|files?|documents?)\s+(?:(?:op naam|met naam|genaamd|named|called|by name)\s+)?(.+)$/i.exec(value);
  if(file) return { mode: "name", extension:pdf?".pdf":null, query: file[1].trim().replace(/^"|"$/g,"") };
  const folder = /^(?:open|zoek|toon|find|show|go to|ga naar)\s+(?:de |het |the )?(?:map|folder|directory)\s+(.+)$/i.exec(value) || /^(?:open|zoek|find|show)\s+(.+?)\s+(?:map|folder|directory)$/i.exec(value);
  if(folder) return { mode: "folder", query: folder[1].trim().replace(/^"|"$/g,"") };
  return null;
}

async function documentText(file,signal) {
  const ext=path.extname(file).toLowerCase();
  const stat=await fs.stat(file);
  if(stat.size>maxBytes)return null;
  if(textExtensions.has(ext))return fs.readFile(file,"utf8");

  if(officeExtensions.has(ext)){
    try {
      const {stdout}=await runFile("unzip",["-Z1",file],{timeout:10000,maxBuffer:2000000});
      const entries=stdout.split(/\r?\n/).filter(name=>/^(?:content\.xml|word\/(?:document|header\d*|footer\d*)\.xml|xl\/(?:sharedStrings|worksheets\/sheet\d+)\.xml|ppt\/slides\/slide\d+\.xml)$/.test(name));
      let text="";
      for(const entry of entries){
        const {stdout:xml}=await runFile("unzip",["-p",file,entry],{timeout:10000,maxBuffer:maxBytes});
        text+=xml.replace(/<\/(?:\w+:)?(?:p|row|si)>/g," ").replace(/<[^>]*>/g,"").replace(/&amp;/g,"&").replace(/&lt;/g,"<").replace(/&gt;/g,">")+" ";
        if(text.length>maxBytes)break;
      }
      return text;
    } catch {return null;}
  }
  return null;
}

export async function search(roots,request,signal) {
  const query=request.query.toLocaleLowerCase();
  const results=[]; const visited=new Set(); let examined=0,skipped=0;
  const pending=[...roots].reverse();
  while(pending.length){
    signal?.throwIfAborted();
    const dir=pending.pop();let real;
    try {real=await fs.realpath(dir);}catch{skipped++;continue;}
    if(visited.has(real))continue;visited.add(real);
    if(request.mode==="folder"&&path.basename(dir).toLocaleLowerCase().includes(query))results.push({path:dir,kind:"folder"});
    if(results.length>=200)return {results,examined,skipped,limited:true};
    try{
      const items=await fs.opendir(dir);
      for await(const entry of items){
        signal?.throwIfAborted();
        const full=path.join(dir,entry.name);
        if(entry.isSymbolicLink())continue;
        if(entry.isDirectory())pending.push(full);
        else if(entry.isFile()&&request.mode!=="folder"){
          if(request.extension&&path.extname(full).toLowerCase()!==request.extension)continue;
          examined++;
          let match=false;
          try{match=request.mode==="name"?entry.name.toLocaleLowerCase().includes(query):path.extname(full).toLowerCase()===".pdf"?(await fs.stat(full)).size<=maxBytes&&await pdfContains(full,query,signal):(await documentText(full,signal))?.toLocaleLowerCase().includes(query);}
          catch{skipped++;}
          if(match)results.push({path:full,kind:"file"});
          if(results.length>=200)return {results,examined,skipped,limited:true};
        }
      }
    }catch(error){if(signal?.aborted)throw error;skipped++;}
  }
  return {results,examined,skipped,limited:false};
}

export async function transcribe(wav,language,settings={}) {
  if(!["nl","en"].includes(language))throw new Error("Selecteer Nederlands of English.");
  const cli=process.env.MAE_WHISPER_BIN || settings.whisperBin || "whisper-cli";
  const model=process.env.MAE_WHISPER_MODEL || settings.whisperModel;
  if(!model)throw new Error("Stel het lokale Whisper-model in.");
  const dir=await fs.mkdtemp(path.join(os.tmpdir(),"mae-voice-"));
  try{
    const input=path.join(dir,"input.wav"),output=path.join(dir,"output");
    await fs.writeFile(input,wav,{mode:0o600});
    await runFile(cli,["-m",model,"-f",input,"-l",language,"-ng","-nt","-sns","-ac","750","-otxt","-of",output],{timeout:180000,maxBuffer:4*1024*1024});
    return (await fs.readFile(output+".txt","utf8")).trim();
  }finally{await fs.rm(dir,{recursive:true,force:true});}
}

export function openLocation(result) {
  const target=result.kind==="folder"?result.path:path.dirname(result.path);
  const command=process.platform==="darwin"?"open":process.platform==="win32"?"explorer.exe":"xdg-open";
  const child=spawn(command,[target],{detached:true,stdio:"ignore"});
  child.on("error",()=>{});child.unref();
}
