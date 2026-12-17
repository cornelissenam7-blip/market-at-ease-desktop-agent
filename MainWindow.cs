using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MarketAtEase.Desktop
{
    internal sealed class MainWindow : Form
    {
        readonly ComboBox windows=new ComboBox();
        readonly TextBox command=new TextBox(), log=new TextBox();
        readonly Button refresh=new Button(), run=new Button(), stop=new Button(), inspect=new Button(), advisor=new Button(), clear=new Button();
        readonly Label status=new Label(); readonly Label indexStatus=new Label(); FolderIndex folderIndex; string[] indexRoots=new string[0]; readonly Button indexSettings=new Button(); readonly System.Windows.Forms.Timer indexTimer=new System.Windows.Forms.Timer(); DateTime nextIndexRefresh=DateTime.UtcNow.AddMinutes(10);
        CancellationTokenSource cancellation;
        CancellationTokenSource recordingFinish;
        readonly ComboBox speechLanguage = new ComboBox(), microphone = new ComboBox();
        readonly Button speak = new Button(), replay = new Button(), audioFile = new Button(); readonly Button retryVoice = new Button();
        readonly CheckBox autoVoice = new CheckBox(); readonly Button folders = new Button();
        byte[] lastRecording;
        readonly Color background=Color.FromArgb(18,27,42), panel=Color.FromArgb(28,40,57), ink=Color.FromArgb(232,239,250), teal=Color.FromArgb(0,140,123);

        [STAThread] static void Main(string[] args)
        {
            if(args.Contains("--self-test")) { SelfTest(); return; }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainWindow());
        }
        public MainWindow()
        {
            Text="Market At Ease | Desktop Agent"; Size=new Size(900,780); MinimumSize=new Size(680,600); StartPosition=FormStartPosition.CenterScreen;
            BackColor=background; ForeColor=ink; Font=new Font("Segoe UI",10);
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(24),ColumnCount=1,RowCount=13};
            foreach(int height in new[]{50,28,42,28,100,48,44,48,28,28,28,28}) layout.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100)); Controls.Add(layout);
            layout.Controls.Add(new Label{Text="Market At Ease",Font=new Font("Segoe UI Semibold",25),Dock=DockStyle.Fill,ForeColor=ink});
            layout.Controls.Add(LabelFor("Kies het venster dat je wilt bedienen"));
            var selector=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,Margin=Padding.Empty}; selector.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));selector.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,130));
            windows.Dock=DockStyle.Fill;windows.DropDownStyle=ComboBoxStyle.DropDownList;windows.AccessibleName="Doelvenster";selector.Controls.Add(windows);
            Style(refresh,"Vernieuwen",panel);selector.Controls.Add(refresh); layout.Controls.Add(selector);
            layout.Controls.Add(LabelFor("Opdracht (Nederlands of Engels)"));
            StyleText(command,false);command.AccessibleName="Opdracht";layout.Controls.Add(command);
            var buttons=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,Margin=Padding.Empty};for(int i=0;i<4;i++)buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
            Style(run,"Uitvoeren",teal);Style(stop,"Stop",Color.FromArgb(152,56,68));Style(inspect,"Bekijk venster",panel);Style(advisor,"AI-voorstel",panel);
            foreach(var button in new[]{run,stop,inspect,advisor})buttons.Controls.Add(button);layout.Controls.Add(buttons);stop.Enabled=false;
            var examples=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty};
            foreach(string example in new[]{"bekijk","scroll omlaag 3","typ Hallo","dubbele bestanden"}) {var button=new Button{AutoSize=true,FlatStyle=FlatStyle.Flat,Text=example,ForeColor=ink,BackColor=panel};button.FlatAppearance.BorderSize=0;button.Click+=delegate{command.Text=example;command.Focus();};examples.Controls.Add(button);}
            clear.Text="Wissen";clear.AutoSize=true;clear.FlatStyle=FlatStyle.Flat;clear.FlatAppearance.BorderSize=0;clear.ForeColor=ink;clear.BackColor=panel;clear.Click+=delegate{command.Clear();command.Focus();};examples.Controls.Add(clear); folders.Text="Mappen";folders.AutoSize=true;folders.Click+=delegate{BrowseFolders();};examples.Controls.Add(folders); retryVoice.Text="Opname opslaan";retryVoice.AutoSize=true;retryVoice.Enabled=false;retryVoice.Click+=delegate{SaveRecording();};examples.Controls.Add(retryVoice);layout.Controls.Add(examples);
            var speechRow = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=5, Margin=Padding.Empty };
            speechRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,150));speechRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));speechRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,155));speechRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,150));speechRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,125));
            speechLanguage.DropDownStyle=ComboBoxStyle.DropDownList;speechLanguage.Items.AddRange(new object[]{"Nederlands","English"});speechLanguage.SelectedIndex=0;speechLanguage.Dock=DockStyle.Fill;speechLanguage.AccessibleName="Spraaktaal";
            microphone.DropDownStyle=ComboBoxStyle.DropDownList;microphone.Dock=DockStyle.Fill;microphone.AccessibleName="Microfoonapparaat";
            foreach(var device in MicrophoneRecorder.Devices())microphone.Items.Add(device);if(microphone.Items.Count>0)microphone.SelectedIndex=microphone.Items.Count>1?1:0;
            Style(speak,"Microfoon",teal);speechRow.Controls.Add(speechLanguage);speechRow.Controls.Add(microphone);speechRow.Controls.Add(speak);Style(replay,"Beluister opname",panel);replay.Enabled=false;speechRow.Controls.Add(replay);Style(audioFile,"Audio openen",panel);speechRow.Controls.Add(audioFile);layout.Controls.Add(speechRow);
            speak.Click+=async delegate { await Dictate(); };
            replay.Click+=async delegate { await ReplayRecording(); };
            audioFile.Click+=async delegate { await DictateFile(); };
            autoVoice.Text="Voer herkende spraakopdracht automatisch uit";autoVoice.Checked=true;autoVoice.Dock=DockStyle.Fill;autoVoice.ForeColor=ink;layout.Controls.Add(autoVoice);
            status.Text="Gereed";status.ForeColor=Color.FromArgb(108,225,184);status.Dock=DockStyle.Fill;layout.Controls.Add(status);
            var indexRow=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,Margin=Padding.Empty};indexRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));indexRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,180));indexStatus.Dock=DockStyle.Fill;indexStatus.ForeColor=ink;indexStatus.Text="Mapindex | Kies je mappen";indexRow.Controls.Add(indexStatus);Style(indexSettings,"Index instellen",panel);indexSettings.Click+=delegate{ConfigureIndex();};indexRow.Controls.Add(indexSettings);layout.Controls.Add(indexRow);layout.Controls.Add(LabelFor("Uitvoer en gevonden bedieningen"));
            StyleText(log,true);log.AccessibleName="Uitvoer";layout.Controls.Add(log);log.Text="Kies een doelvenster. Bekijk venster toont beschikbare knoppen. AI-voorstel gebruikt de officiële Codex-app en vraagt om controle voordat een opdracht wordt uitgevoerd.";
            refresh.Click+=delegate{RefreshWindows();};run.Click+=async delegate{await RunCommand();};stop.Click+=delegate{if(recordingFinish!=null){recordingFinish.Cancel();speak.Enabled=false;stop.Enabled=false;status.Text="Opname afronden...";}else if(cancellation!=null)cancellation.Cancel();};inspect.Click+=async delegate{await InspectWindow();};advisor.Click+=async delegate{await Suggest();};
            FormClosing+=delegate{if(cancellation!=null)cancellation.Cancel();indexTimer.Stop();if(folderIndex!=null)folderIndex.Dispose();};RefreshWindows();command.Focus(); indexTimer.Interval=1000;indexTimer.Tick+=delegate{if(folderIndex==null)return; indexStatus.Text="Mapindex: "+folderIndex.Count.ToString("N0")+" mappen"+(folderIndex.Complete?" | Gereed":" | Opbouwen...");if(DateTime.UtcNow>=nextIndexRefresh){nextIndexRefresh=DateTime.UtcNow.AddMinutes(10);folderIndex.Start();}};indexTimer.Start();Shown+=delegate{LoadIndex();};
        }
        private void LoadIndex()
        {
            try{indexRoots=FolderIndexSettings.Load();if(indexRoots.Length>0)ApplyIndex(indexRoots);}
            catch(Exception error){indexStatus.Text="Mapindex kon niet worden geladen";log.Text=error.Message;}
        }
        private void ConfigureIndex()
        {
            if(cancellation!=null)return;
            try{var chosen=FolderIndexSettings.Choose(this,indexRoots);if(chosen!=null)ApplyIndex(chosen);}
            catch(Exception error){log.Text=error.Message;}
        }
        private void ApplyIndex(string[] roots)
        {
            if(folderIndex!=null)folderIndex.Dispose();
            indexRoots=roots;folderIndex=null;
            if(roots.Length==0){indexStatus.Text="Mapindex | Kies je mappen";return;}
            folderIndex=new FolderIndex(FolderIndexSettings.CachePath(roots),()=>roots);
            nextIndexRefresh=DateTime.UtcNow.AddMinutes(10);
            folderIndex.Start();
        }
        private Label LabelFor(string text) { return new Label{Text=text,Dock=DockStyle.Fill,ForeColor=Color.FromArgb(180,200,224),TextAlign=ContentAlignment.MiddleLeft}; }
        private void Style(Button button,string text,Color color) {button.Text=text;button.Dock=DockStyle.Fill;button.Margin=new Padding(2);button.FlatStyle=FlatStyle.Flat;button.FlatAppearance.BorderSize=0;button.ForeColor=ink;button.BackColor=color;button.Font=new Font("Segoe UI Semibold",10);}
        private void StyleText(TextBox box,bool readOnly) {box.Dock=DockStyle.Fill;box.Multiline=true;box.ScrollBars=ScrollBars.Vertical;box.BackColor=panel;box.ForeColor=ink;box.BorderStyle=BorderStyle.FixedSingle;box.ReadOnly=readOnly;box.Font=new Font("Segoe UI",11);}
        private void RefreshWindows()
        {
            IntPtr previous=windows.SelectedItem is WindowTarget ? ((WindowTarget)windows.SelectedItem).Handle : IntPtr.Zero;
            var entries=DesktopController.Windows();windows.Items.Clear();foreach(var entry in entries)windows.Items.Add(entry);
            int selected=entries.FindIndex(w=>w.Handle==previous);if(selected<0&&entries.Count>0)selected=0;windows.SelectedIndex=selected;
        }
        private WindowTarget Target() {var target=windows.SelectedItem as WindowTarget;if(target==null)throw new InvalidOperationException("Kies een geopend venster.");return target;}
        private void Busy(bool value){run.Enabled=!value;inspect.Enabled=!value;advisor.Enabled=!value;refresh.Enabled=!value;windows.Enabled=!value;stop.Enabled=value;speak.Enabled=!value;speechLanguage.Enabled=!value;microphone.Enabled=!value;autoVoice.Enabled=!value;audioFile.Enabled=!value;folders.Enabled=!value;indexSettings.Enabled=!value;}
        private async Task Perform(Func<CancellationToken,string> operation,string running,Action<string> success=null)
        {
            if(cancellation!=null)return;
            cancellation=new CancellationTokenSource();var token=cancellation.Token;Busy(true);status.Text=running;
            try {string result=await Task.Run(()=>operation(token),token);if(!IsDisposed){status.Text="Gereed";if(success==null)log.Text=result;else success(result);}}
            catch(OperationCanceledException){if(!IsDisposed)status.Text="Gestopt";}
            catch(Exception error){if(!IsDisposed){status.Text="Opdracht gestopt";log.Text=error.Message;}}
            finally{cancellation.Dispose();cancellation=null;if(!IsDisposed)Busy(false);}
        }
        private async Task InspectWindow()
        {try{var target=Target();await Perform(t=>DesktopController.Inspect(target,t),"Venster bekijken...");}catch(Exception error){log.Text=error.Message;}}
        private async Task RunCommand(string spoken=null,string proposedPlan=null)
        {
            if(cancellation!=null)return;
            FileSearchRequest fileRequest; if(proposedPlan==null && FileSearch.TryParse(spoken??command.Text,out fileRequest)){await SearchFiles(fileRequest,spoken);return;}
            string folderQuery; if(proposedPlan==null && FolderCommands.TryParse(spoken??command.Text,out folderQuery)){await OpenFolder(folderQuery,spoken);return;}
            if (proposedPlan==null && SpokenCommand.IsDuplicateRequest(spoken==null?command.Text:SpokenCommand.Normalize(spoken))) { await ScanDuplicates(); return; }
            try {
                var target=Target();var actions=CommandPlanner.Parse(proposedPlan??(spoken==null?command.Text:SpokenCommand.Normalize(spoken)));if(spoken==null)command.Clear();
                await Perform(token=> {
                    var results=new List<string>();if(spoken!=null)results.Add("Herkende tekst: "+spoken);int step=0;
                    foreach(var action in actions){token.ThrowIfCancellationRequested();try{results.Add((++step)+". "+DesktopController.Run(target,action,token));}catch(Exception error){if(error is OperationCanceledException)throw;results.Add("Stap "+step+" gestopt: "+error.Message);throw new InvalidOperationException(String.Join(Environment.NewLine+Environment.NewLine,results));}}
                    return String.Join(Environment.NewLine+Environment.NewLine,results);
                },"Opdracht uitvoeren...");
                if(!IsDisposed)command.Focus();
            }catch(Exception error){status.Text="Controleer opdracht";log.Text=error.Message;}
        }
        private async Task Dictate()
        {
            if (recordingFinish != null) { recordingFinish.Cancel(); speak.Enabled=false; stop.Enabled=false; status.Text="Opname afronden..."; return; }
            if (cancellation != null) return;
            if (!WhisperSpeech.Available) { log.Text="Whisper ontbreekt. Installeer de spraakmodule met setup-speech.ps1."; return; }
            var device=microphone.SelectedItem as MicrophoneDevice;
            if(device==null){log.Text="Geen microfoon beschikbaar.";return;}
            string language=speechLanguage.SelectedIndex==1?"en":"nl";
            var selectedTarget=windows.SelectedItem as WindowTarget;
            lastRecording=null;replay.Enabled=false;retryVoice.Enabled=false;command.Clear();log.Text="Spreek je opdracht rustig uit. De opname stopt automatisch na een korte stilte, of klik één keer op Opname afronden.";cancellation=new CancellationTokenSource(); recordingFinish=new CancellationTokenSource();
            bool execute=autoVoice.Checked; string recognized=null; int loudFrames=0,quietFrames=0;
            var token=cancellation.Token; var finish=recordingFinish.Token;
            Busy(true);speak.Enabled=true;speak.Text="Opname afronden";stop.Text="Opname afronden";status.Text="Microfoon openen | "+(language=="nl"?"Nederlands":"English");
            try {
                byte[] pcm=await Task.Run(()=>MicrophoneRecorder.Record(device,finish,token,level=>{
                    if(level>=110){loudFrames++;quietFrames=0;}else if(loudFrames>=4){quietFrames++;if(quietFrames>=22){try{recordingFinish.Cancel();}catch(ObjectDisposedException){} }}
                      if(IsDisposed||!IsHandleCreated)return;
                    try {BeginInvoke((Action)delegate {if(recordingFinish==null||recordingFinish.IsCancellationRequested)return;int bars=Math.Min(10,(int)(Math.Log10(Math.Max(1,level))*2.5));status.Text="Luisteren | Mic "+new string('|',bars)+(level<40?" (zwak)":"");});}catch(InvalidOperationException){}
                }),token);
                lastRecording=pcm;recordingFinish.Dispose();recordingFinish=null;speak.Enabled=false;speak.Text="Whisper...";stop.Text="Verwerken";stop.Enabled=false;status.Text="Whisper verwerkt "+(pcm.Length/32000.0).ToString("0.0")+" s audio. Even geduld...";
                string transcript=await Task.Run(()=>WhisperSpeech.Transcribe(pcm,language,token,null),token);
                if(!IsDisposed){if(String.IsNullOrWhiteSpace(transcript)){status.Text="Geen spraak herkend";log.Text="Geen woorden gevonden. Beluister de opname of sla deze op om het microfoonsignaal te controleren.";}else{recognized=transcript;ShowRecognized(transcript,execute);}}
            }catch(OperationCanceledException){if(!IsDisposed)status.Text="Gestopt";}
            catch(Exception error){if(!IsDisposed){status.Text="Spraak gestopt";log.Text=error.Message;}}
            finally{if(recordingFinish!=null){recordingFinish.Dispose();recordingFinish=null;}cancellation.Dispose();cancellation=null;if(!IsDisposed){speak.Text="Microfoon";stop.Text="Stop";Busy(false);replay.Enabled=lastRecording!=null;retryVoice.Enabled=lastRecording!=null;}}
            if(!IsDisposed && execute && !String.IsNullOrWhiteSpace(recognized))await ExecuteSpoken(recognized);
        }
        private void ShowRecognized(string transcript,bool execute)
        {
            command.Text=transcript;log.Text="Herkende tekst: "+transcript;status.Text="Spraak klaar | "+(execute?"Opdracht controleren":"Controleer de tekst");command.Focus();
        }
        private async Task DictateFile()
        {
            if(cancellation!=null)return;
            if(!WhisperSpeech.Available){log.Text="Whisper ontbreekt.";return;}
            using(var picker=new OpenFileDialog {Filter="WAV-opname (*.wav)|*.wav",Title="Open een WAV met gesproken opdracht"}){
                if(picker.ShowDialog(this)!=DialogResult.OK)return;
                string language=speechLanguage.SelectedIndex==1?"en":"nl";bool execute=autoVoice.Checked;var target=windows.SelectedItem as WindowTarget;
                string transcript=null;string file=picker.FileName;
                await Perform(token=>WhisperSpeech.TranscribeFile(file,language,token,WhisperSpeech.ContextForWave(file),null),"Whisper verwerkt audiobestand...",result=>{transcript=result;if(String.IsNullOrWhiteSpace(result)){status.Text="Geen spraak herkend";log.Text="Geen woorden gevonden in de opname.";}else ShowRecognized(result,execute);});
                if(execute&&!String.IsNullOrWhiteSpace(transcript))await ExecuteSpoken(transcript);
            }
        }
        private async Task ExecuteSpoken(string transcript)
        {
            string normalized=SpokenCommand.Normalize(transcript);
            FileSearchRequest fileRequest; if(FileSearch.TryParse(normalized,out fileRequest)){await RunCommand(transcript);return;}
            string folderQuery; if(FolderCommands.TryParse(normalized,out folderQuery)){await RunCommand(transcript);return;}
            if(SpokenCommand.IsDuplicateRequest(normalized)){await RunCommand(transcript);return;}
            bool parsed=true;try{CommandPlanner.Parse(normalized);}catch(ArgumentException){parsed=false;}
            if(parsed)await RunCommand(transcript);else await Suggest(true);
        }
        private void SaveRecording()
        {
            if(lastRecording==null)return;
            using(var picker=new SaveFileDialog { Filter="WAV-opname (*.wav)|*.wav", FileName="spraaktest.wav", Title="Sla de laatste microfoonopname lokaal op" })
            {
                if(picker.ShowDialog(this)!=DialogResult.OK)return;
                try{MicrophoneRecorder.WriteWav(picker.FileName,lastRecording);log.Text="Opname opgeslagen: "+picker.FileName;}
                catch(Exception error){log.Text=error.Message;}
            }
        }
        private async Task ReplayRecording()
        {
            if(cancellation!=null||lastRecording==null)return;
            byte[] recording=lastRecording;replay.Enabled=false;speak.Enabled=false;
            try{await Task.Run(()=>{using(var stream=new MemoryStream(MicrophoneRecorder.WaveBytes(recording)))using(var player=new SoundPlayer(stream))player.PlaySync();});}
            catch(Exception error){if(!IsDisposed)log.Text=error.Message;}
            finally{if(!IsDisposed){replay.Enabled=true;speak.Enabled=true;}}
        }
        private void BrowseFolders()
        {
            using(var picker=new FolderBrowserDialog {Description="Kies een map op je pc", ShowNewFolderButton=false})
                if(picker.ShowDialog(this)==DialogResult.OK)
                {
                    command.Text="open map "+picker.SelectedPath;
                    FolderCommands.Open(picker.SelectedPath);
                    log.Text="Map geopend: "+picker.SelectedPath;
                }
        }
        private async Task SearchFiles(FileSearchRequest request,string spoken)
        {
            if(indexRoots.Length==0){log.Text="Kies eerst je zoekmappen via Index instellen.";status.Text="Kies mappen";return;}
            FileSearchResult result=null;
            string[] roots=indexRoots;
            await Perform(token=>{
                result=FileSearch.Find(request,roots,token,count=>{
                    if(!IsDisposed&&IsHandleCreated)try{BeginInvoke((Action)delegate{if(cancellation!=null)status.Text=count.ToString("N0")+" bestanden bekeken...";});}catch(InvalidOperationException){}
                });
                return (spoken==null?"":"Herkende tekst: "+spoken+Environment.NewLine)+result.Matches.Count+" bestanden gevonden. "+result.Examined.ToString("N0")+" bekeken."+ (result.Limited?" Maximaal 200 resultaten; maak je zoekterm specifieker.":"")+(result.Skipped>0?" "+result.Skipped+" niet toegankelijk of onleesbaar.":"");
            },request.Content?"In bestanden zoeken...":"Bestandsnamen zoeken...");
            if(result==null||status.Text!="Gereed"||result.Matches.Count==0)return;
            using(var selection=new Form {Text="Bestanden gevonden: "+request.Query,Width=950,Height=480,StartPosition=FormStartPosition.CenterParent})
            {
                var list=new ListBox {Dock=DockStyle.Fill,HorizontalScrollbar=true};
                foreach(string path in result.Matches)list.Items.Add(path);
                var controls=new FlowLayoutPanel {Dock=DockStyle.Bottom,Height=44};
                var openFolder=new Button {Text="Open locatie",AutoSize=true,DialogResult=DialogResult.OK};
                var close=new Button {Text="Sluiten",AutoSize=true,DialogResult=DialogResult.Cancel};
                controls.Controls.AddRange(new Control[]{openFolder,close});
                selection.Controls.Add(list);selection.Controls.Add(controls);list.SelectedIndex=0;
                if(selection.ShowDialog(this)==DialogResult.OK && list.SelectedItem!=null)
                {
                    string path=(string)list.SelectedItem;
                    try{FolderCommands.Open(Path.GetDirectoryName(path));log.Text+=Environment.NewLine+"Locatie geopend: "+path;}
                    catch(Exception error){log.Text+=Environment.NewLine+error.Message;}
                }
            }
        }
        private async Task OpenFolder(string query,string spoken)
        {
            List<string> matches=null;
            await Perform(token=>{string path=FolderCommands.KnownPath(query); matches=path!=null&&Directory.Exists(path)?new List<string>{path}:Path.IsPathRooted(query)?new List<string>():folderIndex==null?new List<string>():folderIndex.Find(query,token);return matches.Count+" mappen gevonden.";}, "Mappen zoeken...");
            if(matches==null || status.Text!="Gereed")return;
            if(matches.Count==0){log.Text=folderIndex==null?"Kies eerst je mappen via Index instellen.":"Geen toegankelijke map gevonden: "+query;return;}
            string selected=matches[0];
            if(matches.Count>1)
            {
                using(var selection=new Form {Text="Kies de juiste map",Width=900,Height=450,StartPosition=FormStartPosition.CenterParent})
                {
                    var list=new ListBox {Dock=DockStyle.Fill,HorizontalScrollbar=true};
                    foreach(string match in matches)list.Items.Add(match);
                    var button=new Button {Text="Map openen",Dock=DockStyle.Bottom,Height=40,DialogResult=DialogResult.OK};
                    selection.Controls.Add(list);selection.Controls.Add(button);selection.AcceptButton=button;list.SelectedIndex=0;
                    if(selection.ShowDialog(this)!=DialogResult.OK)return;
                    selected=(string)list.SelectedItem;
                }
            }
            try{FolderCommands.Open(selected);log.Text=(spoken==null?"":"Herkende tekst: "+spoken+Environment.NewLine)+"Map geopend: "+selected;}
            catch(Exception error){log.Text=error.Message;status.Text="Opdracht gestopt";}
        }
        private async Task ScanDuplicates()
        {
            using (var picker = new FolderBrowserDialog { Description = "Kies de map waarin je identieke bestanden wilt zoeken.", ShowNewFolderButton = false })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                command.Clear();
                DuplicateScan scan = null;
                await Perform(token => { scan = DuplicateFiles.Scan(picker.SelectedPath, token); return scan.Scanned + " bestanden bekeken. " + scan.Matches.Count + " identieke kopieën gevonden."; }, "Dubbele bestanden zoeken...");
                if (scan == null || status.Text != "Gereed") return;
                if (scan.Matches.Count == 0) { log.Text += Environment.NewLine + scan.Skipped + " bestanden of mappen overgeslagen."; return; }
                using (var review = new DuplicateReviewDialog(scan))
                {
                    if (review.ShowDialog(this) != DialogResult.OK) { status.Text = "Controlelijst gesloten"; return; }
                    await Perform(token => String.Join(Environment.NewLine, DuplicateFiles.Quarantine(scan, review.SelectedFiles, token)), "Geselecteerde kopieën verplaatsen...");
                }
            }
        }
        private async Task Suggest(bool offerExecution=false)
        {
            if(cancellation!=null || String.IsNullOrWhiteSpace(command.Text))return;
            try {
                var target=Target();string request=command.Text;string proposal=null;
                if(MessageBox.Show(this,"Codex ontvangt je opdracht en maximaal 150 zichtbare bedieningsnamen uit het gekozen venster. Je controleert het voorstel voordat je het uitvoert. Verdergaan?","AI-voorstel",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                await Perform(t=>CodexAdvisor.Suggest(request,DesktopController.Inspect(target,t),t),"Codex maakt een voorstel...",result=>{proposal=result;command.Text=result;log.Text="Herkende aanvraag: "+request+Environment.NewLine+"AI-voorstel klaar. Controleer de stappen.";});
                if(offerExecution && proposal!=null && MessageBox.Show(this,"Voer dit voorstel uit in het gekozen venster?"+Environment.NewLine+proposal,"Gesproken opdracht",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes){command.Text=request;await RunCommand(request,proposal);}
            }catch(Exception error){log.Text=error.Message;}
        }
        private static void SelfTest()
        {
            try {
                var plans=CommandPlanner.Parse("bekijk\nscroll omlaag 9999\ntyp \"Hallo wereld\"\nopen https://example.com\ndruk op enter");
                if(plans.Count!=5||plans[1].Amount!=10||plans[2].Text!="Hallo wereld"||plans[3].Kind!=ActionKind.Navigate)throw new Exception("Parser test mislukt");
                bool rejected=false;try{CommandPlanner.Parse("execute powershell");}catch(ArgumentException){rejected=true;}if(!rejected)throw new Exception("Onbekend commando geaccepteerd");
                if(DesktopController.Windows()==null)throw new Exception("Vensterlijst ontbreekt");
                TestDuplicates(); string alias; if(!FolderCommands.TryParse("Open download.",out alias)||FolderCommands.KnownPath(alias)!=FolderCommands.KnownPath("Downloads"))throw new Exception("Download alias mislukt"); string folder; if(!FolderCommands.TryParse("Open the folder Codex.",out folder)||folder!="Codex")throw new Exception("Maptest mislukt"); if(!FolderCommands.Find(Path.GetFileName(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)),new[]{AppDomain.CurrentDomain.BaseDirectory},CancellationToken.None).Any())throw new Exception("Mapzoektest mislukt");
                TestFolderIndex(); TestFileSearch(); Environment.ExitCode=0;
            }catch(Exception){Environment.ExitCode=1;}
        }
        private static void TestFileSearch()
        {
            string root=Path.Combine(Path.GetTempPath(),"MAE-file-test-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string first=Path.Combine(root,"voorbeeld-offerte.txt"),second=Path.Combine(root,"notitie.txt"),office=Path.Combine(root,"demo.docx");
            try
            {
                File.WriteAllText(first,"Zilveren kraan");
                File.WriteAllText(second,"Groene appel");
                using(var archive=System.IO.Compression.ZipFile.Open(office,System.IO.Compression.ZipArchiveMode.Create))
                using(var writer=new StreamWriter(archive.CreateEntry("word/document.xml").Open()))writer.Write("<document><p>blauwe keuken</p></document>");
                FileSearchRequest request;
                if(!FileSearch.TryParse("zoek bestand offerte",out request)||request.Content||FileSearch.Find(request,new[]{root},CancellationToken.None).Matches.Single()!=first)throw new Exception("Naamzoektest mislukt");
                if(!FileSearch.TryParse("zoek bestanden met inhoud groene appel",out request)||!request.Content||FileSearch.Find(request,new[]{root},CancellationToken.None).Matches.Single()!=second)throw new Exception("Inhoudzoektest mislukt");
                if(!FileSearch.TryParse("find files containing blue kitchen",out request)||!request.Content)throw new Exception("Engelse zoekopdracht mislukt");
                if(!FileSearch.TryParse("find files containing blauwe keuken",out request)||FileSearch.Find(request,new[]{root},CancellationToken.None).Matches.Single()!=office)throw new Exception("Word zoektest mislukt");
            }
            finally{foreach(string file in new[]{first,second,office})if(File.Exists(file))File.Delete(file);Directory.Delete(root);}
        }
        private static void TestFolderIndex()
        {
            string root=Path.Combine(Path.GetTempPath(),"MAE-index-test-"+Guid.NewGuid().ToString("N"));
            string match=Path.Combine(root,"Opdracht");
            string cache=Path.Combine(root,"index.txt");
            Directory.CreateDirectory(match);
            try
            {
                using(var index=new FolderIndex(cache,()=>new[]{root}))
                {
                    index.Start();
                    if(index.Find("Opdracht",CancellationToken.None).Single()!=match)throw new Exception("Mapindex lookup mislukt");
                    if(index.Find("Opdra",CancellationToken.None).Single()!=match)throw new Exception("Mapindex gedeeltelijke naam mislukt");
                }
            }
            finally{if(File.Exists(cache))File.Delete(cache);Directory.Delete(match);if(!Directory.EnumerateFileSystemEntries(root).Any())Directory.Delete(root);}
        }
        private static void TestDuplicates()
        {
            string root = Path.Combine(Path.GetTempPath(), "MAE-duplicate-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string keep=Path.Combine(root,"a.txt"), copy=Path.Combine(root,"b.txt"), different=Path.Combine(root,"c.txt");
            string stale=Path.Combine(root,"d.txt");
            File.WriteAllText(keep,"same"); File.WriteAllText(copy,"same"); File.WriteAllText(different,"else"); File.WriteAllText(stale,"same");
            File.SetLastWriteTimeUtc(keep, DateTime.UtcNow.AddDays(-1));
            string quarantine=null;
            try {
                var scan=DuplicateFiles.Scan(root,CancellationToken.None);
                if(scan.Matches.Count!=2||scan.Matches.Any(match=>match.KeepPath!=keep))throw new Exception("Detectie mislukt");
                File.WriteAllText(stale,"new!");
                var report=DuplicateFiles.Quarantine(scan,scan.Matches,CancellationToken.None);
                quarantine=report[0].Substring("Quarantaine: ".Length);
                if(!File.Exists(keep)||File.Exists(copy)||!File.Exists(different)||!File.Exists(stale)||!File.Exists(Path.Combine(quarantine,"b.txt")))throw new Exception("Verplaatsen of gewijzigde-bestandcontrole mislukt");
                if(DuplicateFiles.Scan(root,CancellationToken.None).Matches.Count!=0)throw new Exception("Quarantaine moet worden overgeslagen");
            } finally {
                foreach(string file in new[]{keep,copy,different,stale}) if(File.Exists(file))File.Delete(file);
                if(quarantine!=null && Directory.Exists(quarantine)){string item=Path.Combine(quarantine,"b.txt");if(File.Exists(item))File.Delete(item);Directory.Delete(quarantine);}
                string q=Path.Combine(root,"MarketAtEase-Quarantaine");if(Directory.Exists(q)&&!Directory.EnumerateFileSystemEntries(q).Any())Directory.Delete(q);
                if(!Directory.EnumerateFileSystemEntries(root).Any())Directory.Delete(root);
            }
        }
    }
}












