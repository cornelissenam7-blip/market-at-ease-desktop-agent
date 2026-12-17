import assert from "node:assert/strict";
import fs from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import {spawn} from "node:child_process";
import {fileURLToPath} from "node:url";
import {createPdfFixture} from "./pdf-fixture.mjs";
const root=await fs.mkdtemp(path.join(os.tmpdir(),"mae-platform-test-"));
const data=path.join(root,"documents"),config=path.join(root,"config");
await fs.mkdir(data);
await fs.writeFile(path.join(data,"test.pdf"),createPdfFixture());
const child=spawn(process.execPath,[fileURLToPath(new URL("server.mjs",import.meta.url))],{
 env:{...process.env,XDG_CONFIG_HOME:config},stdio:["ignore","pipe","pipe"],windowsHide:true
});
let stderr="";
child.stderr.on("data",data=>stderr+=data);
try{
 const url=await new Promise((resolve,reject)=>{
   let output="";
   const timer=setTimeout(()=>reject(Error("Server startup timeout: "+stderr)),15000);
   child.stdout.on("data",data=>{output+=data;const match=output.match(/http:\/\/127\.0\.0\.1:\d+/);if(match){clearTimeout(timer);resolve(match[0]);}});
   child.once("exit",code=>{clearTimeout(timer);reject(Error("Server exited "+code+": "+stderr));});
 });
 const html=await (await fetch(url)).text();
 const session=html.match(/const key="([a-f0-9]{48})"/)?.[1];assert.ok(session);
 const headers={"x-mae-session":session,"content-type":"application/json"};
 async function post(route,body) {
   const response=await fetch(url+route,{method:"POST",headers,body:JSON.stringify(body)});
   const result=await response.json();assert.ok(response.ok,JSON.stringify(result));return result;
 }
 assert.equal((await fetch(url+"/settings")).status,403);
 await post("/settings",{roots:[data]});
 const result=await post("/search",{command:"zoek bestanden met inhoud gouden handgreep"});
 assert.equal(result.results.length,1);assert.equal(path.basename(result.results[0].path),"test.pdf");
 const other=await post("/search",{command:"find files containing missing words"});
 assert.equal(other.results.length,0);
 console.log("Local HTTP service and PDF search passed on "+process.platform+" "+process.arch+".");
}finally{
 child.kill();await new Promise(resolve=>{if(child.exitCode!==null||child.signalCode!==null)resolve();else child.once("exit",resolve);});
 await fs.rm(root,{recursive:true,force:true});
}
