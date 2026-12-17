using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MarketAtEase.Desktop
{
    internal sealed class MicrophoneDevice
    {
        public uint Id;
        public string Name;
        public override string ToString() { return Name; }
    }

    internal static class MicrophoneRecorder
    {
        private const uint CallbackEvent = 0x00050000, HeaderDone = 1;
        private const int SampleRate = 16000, NativeSampleRate = 48000, NativeChannels = 2, BufferBytes = 19200;
        private const int MaxBytes = NativeSampleRate * NativeChannels * 2 * 60;
        [StructLayout(LayoutKind.Sequential)]
        private struct WaveFormat { public ushort FormatTag, Channels; public uint SamplesPerSec, AvgBytesPerSec; public ushort BlockAlign, BitsPerSample, ExtraSize; }
        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHeader { public IntPtr Data; public uint BufferLength, BytesRecorded; public UIntPtr User; public uint Flags, Loops; public IntPtr Next; public UIntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WaveInCaps { public ushort Manufacturer, Product; public uint DriverVersion; [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Name; public uint Formats; public ushort Channels, Reserved; }
        private sealed class Buffer { public IntPtr Header, Data; public bool Prepared; }
        [DllImport("winmm.dll")] private static extern uint waveInGetNumDevs();
        [DllImport("winmm.dll", CharSet=CharSet.Unicode)] private static extern uint waveInGetDevCapsW(UIntPtr id, out WaveInCaps caps, uint size);
        [DllImport("winmm.dll")] private static extern uint waveInOpen(out IntPtr handle, uint id, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")] private static extern uint waveInPrepareHeader(IntPtr handle, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern uint waveInAddBuffer(IntPtr handle, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern uint waveInStart(IntPtr handle);
        [DllImport("winmm.dll")] private static extern uint waveInReset(IntPtr handle);
        [DllImport("winmm.dll")] private static extern uint waveInUnprepareHeader(IntPtr handle, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern uint waveInClose(IntPtr handle);
        [DllImport("winmm.dll", CharSet=CharSet.Unicode)] private static extern uint waveInGetErrorTextW(uint error, StringBuilder text, uint length);

        public static List<MicrophoneDevice> Devices()
        {
            var list = new List<MicrophoneDevice>();
            if (waveInGetNumDevs() > 0) list.Add(new MicrophoneDevice { Id=UInt32.MaxValue, Name="Standaardmicrofoon" });
            for (uint i=0; i<waveInGetNumDevs(); i++)
            {
                WaveInCaps caps;
                if (waveInGetDevCapsW(new UIntPtr(i),out caps,(uint)Marshal.SizeOf(typeof(WaveInCaps)))==0)
                    list.Add(new MicrophoneDevice { Id=i, Name=caps.Name });
            }
            return list;
        }

        public static byte[] Record(MicrophoneDevice device, CancellationToken finish, CancellationToken cancel, Action<int> level)
        {
            var format = new WaveFormat { FormatTag=1, Channels=NativeChannels, SamplesPerSec=NativeSampleRate, AvgBytesPerSec=NativeSampleRate*NativeChannels*2, BlockAlign=NativeChannels*2, BitsPerSample=16 };
            uint headerSize=(uint)Marshal.SizeOf(typeof(WaveHeader));
            IntPtr handle=IntPtr.Zero;
            var buffers=new List<Buffer>();
            var pending=new Queue<Buffer>();
            using(var signal=new AutoResetEvent(false))
            using(var audio=new MemoryStream())
            {
                try {
                    Check(waveInOpen(out handle,device.Id,ref format,signal.SafeWaitHandle.DangerousGetHandle(),IntPtr.Zero,CallbackEvent));
                    for(int i=0;i<4;i++) {
                        var buffer=new Buffer(); buffers.Add(buffer);
                        buffer.Data=Marshal.AllocHGlobal(BufferBytes); buffer.Header=Marshal.AllocHGlobal((int)headerSize);
                        Marshal.StructureToPtr(new WaveHeader{Data=buffer.Data,BufferLength=BufferBytes},buffer.Header,false);
                        Check(waveInPrepareHeader(handle,buffer.Header,headerSize));buffer.Prepared=true;
                        Check(waveInAddBuffer(handle,buffer.Header,headerSize));
                        pending.Enqueue(buffer);
                    }
                    Check(waveInStart(handle));
                    while(!finish.IsCancellationRequested && audio.Length<MaxBytes) {
                        cancel.ThrowIfCancellationRequested(); signal.WaitOne(100);
                        while(pending.Count>0) {
                            var buffer=pending.Peek();
                            var header=(WaveHeader)Marshal.PtrToStructure(buffer.Header,typeof(WaveHeader));
                            if((header.Flags & HeaderDone)==0)break;
                            pending.Dequeue();Append(audio,buffer,header,level);
                            Check(waveInAddBuffer(handle,buffer.Header,headerSize));pending.Enqueue(buffer);
                        }
                    }
                    cancel.ThrowIfCancellationRequested();
                    Check(waveInReset(handle));
                    foreach(var buffer in pending) {
                        var header=(WaveHeader)Marshal.PtrToStructure(buffer.Header,typeof(WaveHeader));
                        if((header.Flags & HeaderDone)!=0)Append(audio,buffer,header,level);
                    }
                    return ConvertStereoToMono(audio.ToArray());
                } finally {
                    if(handle!=IntPtr.Zero) waveInReset(handle);
                    foreach(var buffer in buffers) {
                        if(buffer.Prepared)waveInUnprepareHeader(handle,buffer.Header,headerSize);
                        if(buffer.Header!=IntPtr.Zero)Marshal.FreeHGlobal(buffer.Header);
                        if(buffer.Data!=IntPtr.Zero)Marshal.FreeHGlobal(buffer.Data);
                    }
                    if(handle!=IntPtr.Zero)waveInClose(handle);
                }
            }
        }
        private static void Append(MemoryStream audio,Buffer buffer,WaveHeader header,Action<int> level)
        {
            int length=Math.Min((int)header.BytesRecorded,BufferBytes);length-=length%(NativeChannels*2);
            length=(int)Math.Min(length,MaxBytes-audio.Length);if(length<=0)return;
            byte[] data=new byte[length];Marshal.Copy(buffer.Data,data,0,length);
            double left=0,right=0;
            for(int i=0;i<length;i+=4){short l=BitConverter.ToInt16(data,i),r=BitConverter.ToInt16(data,i+2);left+=(double)l*l;right+=(double)r*r;}
            level((int)Math.Sqrt(Math.Max(left,right)/(length/4)));audio.Write(data,0,length);
        }
        internal static byte[] ConvertStereoToMono(byte[] input)
        {
            // Realtek's native 48 kHz stereo signal: use the stronger channel for the complete recording.
            double left=0,right=0;
            for(int i=0;i+3<input.Length;i+=4){short l=BitConverter.ToInt16(input,i),r=BitConverter.ToInt16(input,i+2);left+=(double)l*l;right+=(double)r*r;}
            int channel=right>left?2:0;
            byte[] output=new byte[(input.Length/12)*2];
            // Average three input frames before decimation, reducing high-frequency aliasing.
            for(int i=0,j=0;j+1<output.Length;i+=12,j+=2) {
                int sample=(BitConverter.ToInt16(input,i+channel)+BitConverter.ToInt16(input,i+4+channel)+BitConverter.ToInt16(input,i+8+channel))/3;
                output[j]=(byte)(sample&255);output[j+1]=(byte)((sample>>8)&255);
            }
            return output;
        }
        private static void Check(uint result)
        {
            if(result==0)return;
            var message=new StringBuilder(256);waveInGetErrorTextW(result,message,256);
            throw new InvalidOperationException("Microfoonfout: "+message);
        }
        public static void WriteWav(string path,byte[] pcm) {File.WriteAllBytes(path,WaveBytes(pcm));}
        public static byte[] WaveBytes(byte[] pcm)
        {
            if(pcm.Length<SampleRate)throw new InvalidOperationException("Opname te kort. Spreek minimaal een halve seconde.");
            int peak=0;for(int i=0;i<pcm.Length-1;i+=2)peak=Math.Max(peak,Math.Abs((int)BitConverter.ToInt16(pcm,i)));
            if(peak<100)throw new InvalidOperationException("Geen duidelijk microfoonsignaal. Controleer de gekozen microfoon en het volume.");
            double gain=Math.Max(1,Math.Min(10,24000.0/peak));
            var normalized=(byte[])pcm.Clone();
            for(int i=0;i<normalized.Length-1;i+=2) {
                int value=(int)(BitConverter.ToInt16(normalized,i)*gain);value=Math.Max(-32768,Math.Min(32767,value));
                normalized[i]=(byte)(value&255);normalized[i+1]=(byte)((value>>8)&255);
            }
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream)) {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));writer.Write(36+normalized.Length);writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);writer.Write((ushort)1);writer.Write((ushort)1);writer.Write(SampleRate);writer.Write(SampleRate*2);writer.Write((ushort)2);writer.Write((ushort)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));writer.Write(normalized.Length);writer.Write(normalized);writer.Flush();return stream.ToArray();
            }
        }
    }

    internal static class WhisperSpeech
    {
        private static string Root { get { string configured=Environment.GetEnvironmentVariable("MAE_WHISPER_DIR"); if(!String.IsNullOrWhiteSpace(configured))return configured; string local=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"speech"); if(Directory.Exists(local))return local; return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","dist","speech")); } }
        public static bool Available { get { return File.Exists(Path.Combine(Root,"Release","whisper-cli.exe")) && File.Exists(Path.Combine(Root,"ggml-large-v3-turbo-q5_0.bin")); } }
        public static string Transcribe(byte[] pcm,string language,CancellationToken cancel,string vocabulary=null)
        {
            string directory=Path.Combine(Path.GetTempPath(),"MAE-speech-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
            string wave=Path.Combine(directory,"recording.wav");
            try{MicrophoneRecorder.WriteWav(wave,pcm);return TranscribeFile(wave,language,cancel,ContextForSeconds(pcm.Length/32000.0),vocabulary);}
            finally{if(File.Exists(wave))File.Delete(wave);if(Directory.Exists(directory)&&!Directory.EnumerateFileSystemEntries(directory).Any())Directory.Delete(directory);}
        }
        public static string TranscribeFile(string wave,string language,CancellationToken cancel,int audioContext=0,string vocabulary=null)
        {
            if(!Available)throw new InvalidOperationException("Whisper ontbreekt. Installeer de spraakmodule met setup-speech.ps1.");
            if(language!="nl"&&language!="en")throw new ArgumentException("Kies Nederlands of Engels.");
            string exe=Path.Combine(Root,"Release","whisper-cli.exe"),model=Path.Combine(Root,"ggml-large-v3-turbo-q5_0.bin");
            string output=Path.Combine(Path.GetTempPath(),"MAE-transcript-"+Guid.NewGuid().ToString("N"));
            var args=new List<string>{"-m",model,"-f",Path.GetFullPath(wave),"-l",language,"-t",Math.Min(6,Math.Max(1,Environment.ProcessorCount)).ToString(),"-ng","-nt","-sns","-otxt","-of",output};
            if(audioContext>0){args.Add("-ac");args.Add(audioContext.ToString());}
            
            var settings=new ProcessStartInfo{FileName=exe,Arguments=String.Join(" ",args.Select(Quote)),WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
            try {
                using(var process=Process.Start(settings)) {
                    process.OutputDataReceived+=(sender,e)=>{};process.ErrorDataReceived+=(sender,e)=>{};process.BeginOutputReadLine();process.BeginErrorReadLine();
                    var timer=Stopwatch.StartNew();
                    while(!process.WaitForExit(150)) {
                        if(cancel.IsCancellationRequested||timer.Elapsed.TotalSeconds>180) {try{process.Kill();}catch(InvalidOperationException){}cancel.ThrowIfCancellationRequested();throw new TimeoutException("Whisper reageert niet op tijd.");}
                    }
                    if(process.ExitCode!=0||!File.Exists(output+".txt"))throw new InvalidOperationException("Whisper kon deze opname niet verwerken.");
                }
                string text=File.ReadAllText(output+".txt",Encoding.UTF8).Trim(); return SpokenCommand.RemoveRepeatedSentence(text);
            } finally{if(File.Exists(output+".txt"))File.Delete(output+".txt");}
        }
        internal static int ContextForWave(string file)
        {
            using(var stream=File.OpenRead(file))using(var reader=new BinaryReader(stream)) {
                if(stream.Length<44||new String(reader.ReadChars(4))!="RIFF")return 0;
                reader.ReadUInt32();if(new String(reader.ReadChars(4))!="WAVE")return 0;
                uint byteRate=0,dataSize=0;
                while(stream.Position+8<=stream.Length){string id=new String(reader.ReadChars(4));uint size=reader.ReadUInt32();long next=stream.Position+size+(size%2);if(next>stream.Length+1)break;
                    if(id=="fmt "&&size>=16){reader.ReadUInt16();reader.ReadUInt16();reader.ReadUInt32();byteRate=reader.ReadUInt32();}
                    else if(id=="data"){dataSize=size;}
                    if(byteRate>0&&dataSize>0)return ContextForSeconds((double)dataSize/byteRate);
                    stream.Position=next;
                }return 0;
            }
        }
        internal static int ContextForSeconds(double seconds) {return Math.Min(1500,Math.Max(750,(int)Math.Ceiling((seconds+2.0)*50)));}
        internal static byte[] TrimSilence(byte[] pcm)
        {
            const int frameBytes=640; // 20 ms at 16 kHz, mono PCM16.
            int frames=pcm.Length/frameBytes;if(frames<35)return pcm;
            var levels=new double[frames];
            for(int frame=0;frame<frames;frame++) {
                double sum=0;int start=frame*frameBytes;
                for(int i=start;i<start+frameBytes;i+=2){int sample=BitConverter.ToInt16(pcm,i);sum+=(double)sample*sample;}
                levels[frame]=Math.Sqrt(sum/(frameBytes/2));
            }
            var sorted=levels.OrderBy(value=>value).ToArray();double peak=sorted[sorted.Length-1];double noise=sorted[sorted.Length/5];
            double threshold=Math.Max(90,Math.Min(peak*0.15,noise*3.0));
            int first=Array.FindIndex(levels,value=>value>threshold),last=Array.FindLastIndex(levels,value=>value>threshold);
            if(first<0||last-first<5)return pcm;
            int begin=Math.Max(0,first-25)*frameBytes,end=Math.Min(pcm.Length,(last+26)*frameBytes);
            if(end-begin<16000||end-begin>=pcm.Length)return pcm;
            var result=new byte[end-begin];Buffer.BlockCopy(pcm,begin,result,0,result.Length);return result;
        }
        private static string Quote(string value) {
            var result=new StringBuilder("\"");int slashes=0;
            foreach(char ch in value){if(ch=='\\'){slashes++;continue;}if(ch=='\"')result.Append('\\',slashes*2+1);else result.Append('\\',slashes);result.Append(ch);slashes=0;}
            return result.Append('\\',slashes*2).Append('"').ToString();
        }
    }
}







