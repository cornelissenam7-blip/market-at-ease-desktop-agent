import assert from "node:assert/strict";
import fs from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import {transcribe,parseCommand,search} from "./core.mjs";
const root=await fs.mkdtemp(path.join(os.tmpdir(),"mae-voice-ci-"));
try{
 await fs.writeFile(path.join(root,"offerte.txt"),"Voorbeeld document.");
 await fs.writeFile(path.join(root,"english-note.txt"),"A green apple in the test document.");
 for(const [language,expected] of [["nl","offerte.txt"],["en","english-note.txt"]]){
   const audio=await fs.readFile(new URL("test-audio/"+language+"-file-search.wav",import.meta.url));
   const text=await transcribe(audio,language);
   console.log(language+" transcript: "+text);
   const command=parseCommand(text);assert.ok(command,"Transcription did not produce a recognized search command.");
   const result=await search([root],command);
   assert.deepEqual(result.results.map(x=>path.basename(x.path)),[expected]);
 }
 console.log("Synthetic Dutch and English spoken commands passed on "+process.platform+" "+process.arch+".");
}finally{await fs.rm(root,{recursive:true,force:true});}
