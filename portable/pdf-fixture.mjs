import { deflateSync } from "node:zlib";

// Synthetic two-page PDF, with Flate compressed content streams.
export function createPdfFixture(){
  function stream(text){
    const compressed=deflateSync(Buffer.from("BT /F1 12 Tf 30 700 Td ("+text+") Tj ET","ascii"));
    return Buffer.concat([Buffer.from("<< /Length "+compressed.length+" /Filter /FlateDecode >>\nstream\n"),compressed,Buffer.from("\nendstream")]);
  }
  const objects=[
    "<< /Type /Catalog /Pages 2 0 R >>",
    "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 5 0 R >> >> /Contents 6 0 R >>",
    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 5 0 R >> >> /Contents 7 0 R >>",
    "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
    stream("Violette koelkast"),
    stream("Tweede pagina: gouden handgreep")
  ];
  return assemble(objects);
}
function assemble(objects){
  const parts=[Buffer.from("%PDF-1.4\n")];
  const offsets=[0];let size=parts[0].length;
  for(let index=0;index<objects.length;index++){
    offsets.push(size);
    const part=Buffer.concat([Buffer.from((index+1)+" 0 obj\n"),Buffer.from(objects[index]),Buffer.from("\nendobj\n")]);
    parts.push(part);size+=part.length;
  }
  const xref="xref\n0 "+offsets.length+"\n0000000000 65535 f \n"+offsets.slice(1).map(offset=>String(offset).padStart(10,"0")+" 00000 n \n").join("")+"trailer\n<< /Size "+offsets.length+" /Root 1 0 R >>\nstartxref\n"+size+"\n%%EOF\n";
  parts.push(Buffer.from(xref));return Buffer.concat(parts);
}

export async function createScannedPdfFixture(){
  const {createCanvas}=await import("@napi-rs/canvas");
  const width=1000,height=250;
  const canvas=createCanvas(width,height),ctx=canvas.getContext("2d");
  ctx.fillStyle="#ffffff";ctx.fillRect(0,0,width,height);
  ctx.fillStyle="#000000";ctx.font=process.platform==="linux"?"48px DejaVu Sans":"48px Arial";ctx.fillText("Gescande opdracht rode spoelbak",30,95);
  const ink=ctx.getImageData(0,0,width,height).data; if(!ink.some((value,index)=>index%4===0&&value<100))throw Error("OCR test fixture has no rendered text.");
  const jpeg=canvas.toBuffer("image/jpeg");
  const drawing="q 500 0 0 125 30 650 cm /Im0 Do Q";
  return assemble([
    "<< /Type /Catalog /Pages 2 0 R >>",
    "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>",
    Buffer.concat([Buffer.from("<< /Type /XObject /Subtype /Image /Width "+width+" /Height "+height+" /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length "+jpeg.length+" >>\nstream\n"),jpeg,Buffer.from("\nendstream")]),
    "<< /Length "+drawing.length+" >>\nstream\n"+drawing+"\nendstream"
  ]);
}