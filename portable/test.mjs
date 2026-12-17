import assert from "node:assert/strict";
import fs from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import {parseCommand,search} from "./core.mjs";
import {createPdfFixture,createScannedPdfFixture} from "./pdf-fixture.mjs";
import {pdfText} from "./pdf-extract.mjs";
const root=await fs.mkdtemp(path.join(os.tmpdir(),"mae-portable-test-"));
try{
 const folder=path.join(root,"Opdracht");await fs.mkdir(folder);await fs.writeFile(path.join(folder,"offerte.txt"),"Zilveren kraan");
 assert.equal((await search([root],parseCommand("open map Opdracht"))).results[0].path,folder);
 assert.equal((await search([root],parseCommand("zoek bestand offerte"))).results.length,1);
 assert.equal((await search([root],parseCommand("find files containing zilveren kraan"))).results.length,1);
 assert.equal((await search([root],parseCommand("zoek bestanden met inhoud zilveren kraan"))).results.length,1);
 const pdf=path.join(folder,"test-document.pdf");await fs.writeFile(pdf,createPdfFixture());
 assert.match(await pdfText(pdf),/Violette koelkast/);
 assert.equal((await search([root],parseCommand("zoek bestanden met inhoud gouden handgreep"))).results[0].path,pdf);
 assert.equal((await search([root],parseCommand("find files containing violette koelkast"))).results[0].path,pdf);
 assert.equal((await search([root],parseCommand("find files containing nonexistent text"))).results.length,0);
 assert.equal((await search([root],parseCommand("zoek PDF met inhoud gouden handgreep"))).results[0].path,pdf);
 assert.equal((await search([root],parseCommand("find PDFs containing violette koelkast"))).results[0].path,pdf);
 console.log("Portable folder, filename, Dutch/English content and compressed two-page PDF tests passed on "+process.platform+" "+process.arch+".");
 if(process.argv.includes("--ocr")){ const scan=path.join(folder,"scanned.pdf");await fs.writeFile(scan,await createScannedPdfFixture());assert.match(await pdfText(scan),/rode spoelbak/i);assert.equal((await search([root],parseCommand("zoek bestanden met inhoud rode spoelbak"))).results[0].path,scan);console.log("Scanned PDF OCR content search passed."); }
}finally{await fs.rm(root,{recursive:true,force:true});}
