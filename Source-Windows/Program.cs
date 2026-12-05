using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Drawing;
using System.Windows.Forms;

namespace SilentTyper;
record Step(string? Text = null, int Key = 0, bool CorrectionPause = false, bool SentencePause = false);
static class Plan {
    public static List<Step> Build(string text, bool mistakes, Func<int>? interval = null) {
        interval ??= () => Random.Shared.Next(20, 36);
        var chars = new List<string>(); var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext()) chars.Add(elements.GetTextElement());
        var result = new List<Step>(); int cursor = 0, words = 0, nextMistake = Math.Max(1, interval());
        while (cursor < chars.Count) {
            if (string.IsNullOrWhiteSpace(chars[cursor])) { result.Add(new(chars[cursor++])); continue; }
            int start = cursor; while (cursor < chars.Count && !string.IsNullOrWhiteSpace(chars[cursor])) cursor++;
            var word = chars.GetRange(start, cursor - start); words++;
            bool eligible = word.Count >= 3 && word.All(c => c.Length == 1 && ((c[0] >= 'A' && c[0] <= 'Z') || (c[0] >= 'a' && c[0] <= 'z')));
            if (mistakes && words >= nextMistake && eligible) {
                var typo = new List<string>(word); int position = word.Count / 2;
                typo[position] = word[position] == "e" ? "r" : "e";
                result.AddRange(typo.Select(c => new Step(c)));
                result.Add(new(CorrectionPause: true));
                result.AddRange(Enumerable.Repeat(new Step(Key: 8), typo.Count));
                result.Add(new(CorrectionPause: true));
                result.AddRange(word.Select(c => new Step(c)));
                nextMistake = words + Math.Max(1, interval());
            } else result.AddRange(word.Select(c => new Step(c)));
        }
        var final = new List<Step>();
        const string closers = "\"'”’)]";
        for (int i = 0; i < result.Count; i++) {
            final.Add(result[i]);
            string? c = result[i].Text;
            if (c == null || c.Length != 1 || !".!?".Contains(c)) continue;
            int next = i + 1;
            while (next < result.Count && result[next].Text is string close && close.Length == 1 && closers.Contains(close)) next++;
            bool boundary = next == result.Count || (result[next].Text is string following && string.IsNullOrWhiteSpace(following));
            if (boundary && next == i + 1) final.Add(new(SentencePause: true));
        }
        for (int i = final.Count - 1; i >= 0; i--) {
            string? c = final[i].Text;
            if (c == null || c.Length != 1 || !closers.Contains(c)) continue;
            bool boundary = i + 1 == final.Count || (final[i + 1].Text is string n && string.IsNullOrWhiteSpace(n));
            if (!boundary) continue;
            int previous = i - 1;
            while (previous >= 0 && final[previous].Text is string pc && pc.Length == 1 && closers.Contains(pc)) previous--;
            if (previous >= 0 && final[previous].Text is string terminal && terminal.Length == 1 && ".!?".Contains(terminal)) final.Insert(i + 1, new(SentencePause: true));
        }
        return final;
    }
}
static class Native {
    [StructLayout(LayoutKind.Sequential)] public struct Keyboard { public ushort Key, Scan; public uint Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Explicit)] public struct Union { [FieldOffset(0)] public Keyboard Keyboard; [FieldOffset(0)] public Mouse Mouse; }
    [StructLayout(LayoutKind.Sequential)] public struct Mouse { public int X,Y; public uint Data,Flags,Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] public struct Input { public uint Type; public Union Data; }
    [DllImport("user32.dll", SetLastError=true)] public static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    public static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
    public static bool Send(Step step) {
        var inputs = new List<Input>();
        void Add(ushort key, ushort scan, uint flags) => inputs.Add(new Input { Type = 1, Data = new Union { Keyboard = new Keyboard { Key = key, Scan = scan, Flags = flags } } });
        if (step.Key != 0) { Add((ushort)step.Key, 0, 0); Add((ushort)step.Key, 0, 2); }
        else foreach (char c in step.Text!) { Add(0, c, 4); Add(0, c, 6); }
        return SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<Input>()) == inputs.Count;
    }
}
sealed class MainForm : Form {
    readonly TextBox text = new() { Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, AcceptsTab = true, ShortcutsEnabled = true, Dock = DockStyle.Fill };
    readonly TrackBar speed = new() { Minimum = 100, Maximum = 4000, Value = 1000, Dock = DockStyle.Fill, TickFrequency = 500 };
    readonly CheckBox mistakes = new() { Text = "Occasional mistakes — erase and retype a word every 20–35 words", AutoSize = true };
    readonly CheckBox allowKeys = new() { Text = "Allow line breaks and tabs (Return can submit forms)", AutoSize = true };
    readonly TextBox seconds = new() { Text = "45", Width = 65, ShortcutsEnabled = true };
    readonly Label status = new() { Text = "Paste text, press Start, then click the destination within 5 seconds.", AutoSize = false, Dock = DockStyle.Fill };
    readonly Button start = new() { Text = "Start typing", AutoSize = true };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 25 };
    List<Step> steps = new(); int index; uint targetPID; bool counting, running, sentenceWaiting; DateTime countdownEnd, nextTick, resumeAt; double sentenceDuration, interval;
    readonly string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SilentTyper", "sentenceSeconds.txt");
    public MainForm() {
        Text = "Silent Typer"; ClientSize = new Size(640, 590); MinimumSize = new Size(640, 590); Font = new Font("Segoe UI", 10); KeyPreview = true;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), ColumnCount = 1, RowCount = 9 };
        layout.RowStyles.Add(new(SizeType.Absolute, 44)); layout.RowStyles.Add(new(SizeType.Percent, 100));
        foreach (int height in new[]{28,48,30,40,30,42,54}) layout.RowStyles.Add(new(SizeType.Absolute,height));
        layout.Controls.Add(new Label { Text = "Type text into another app", Font = new Font(Font.FontFamily, 17, FontStyle.Bold), AutoSize = true }, 0,0);
        layout.Controls.Add(text,0,1);
        layout.Controls.Add(new Label {Text = "Typing speed: slow (1) → fast (40 characters/second)", AutoSize = true},0,2);
        layout.Controls.Add(speed,0,3); layout.Controls.Add(mistakes,0,4);
        var pauseRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        pauseRow.Controls.Add(new Label { Text = "Pause after each sentence:", AutoSize = true, Padding = new Padding(0,5,0,0) }); pauseRow.Controls.Add(seconds);
        pauseRow.Controls.Add(new Label {Text = "seconds (0 = off)", AutoSize = true, Padding = new Padding(0,5,0,0)}); layout.Controls.Add(pauseRow,0,5);
        layout.Controls.Add(allowKeys,0,6);
        var buttons = new FlowLayoutPanel {Dock = DockStyle.Fill}; buttons.Controls.Add(start);
        var stop = new Button {Text = "Stop (Escape)", AutoSize = true}; buttons.Controls.Add(stop); layout.Controls.Add(buttons,0,7); layout.Controls.Add(status,0,8); Controls.Add(layout);
        var menu = new ContextMenuStrip();
        menu.Items.Add("Cut", null, (_,_)=>text.Cut()); menu.Items.Add("Copy", null, (_,_)=>text.Copy()); menu.Items.Add("Paste", null, (_,_)=>text.Paste()); menu.Items.Add("Select All", null, (_,_)=>text.SelectAll()); text.ContextMenuStrip = menu;
        try { if (int.TryParse(File.ReadAllText(settingsPath),out int n) && n>=0 && n<=3600) seconds.Text=n.ToString(); } catch { }
        start.Click += (_,_) => StartTyping(); stop.Click += (_,_)=>StopTyping();
        KeyDown += (_, e) => {if(e.KeyCode==Keys.Escape){StopTyping(); e.Handled=true;}};
        timer.Tick += (_,_)=>Tick(); timer.Start();
        Microsoft.Win32.SystemEvents.PowerModeChanged += PowerChanged;
        FormClosed += (_,_)=> {timer.Stop(); Microsoft.Win32.SystemEvents.PowerModeChanged -= PowerChanged;};
    }
    void PowerChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e) {if(e.Mode==Microsoft.Win32.PowerModes.Suspend && IsHandleCreated) BeginInvoke((Action)(()=>StopTyping()));}
    void StopTyping(string message="Stopped. Paste text and press Start when ready.") {counting=running=sentenceWaiting=false; start.Enabled=true; status.Text=message;}
    void StartTyping() {
        StopTyping(); if(text.Text.Length==0){status.Text="Paste some text first.";return;}
        if(!int.TryParse(seconds.Text,out int duration)||duration<0||duration>3600){status.Text="Enter a sentence pause from 0 to 3600 seconds.";return;}
        sentenceDuration=duration; interval=100.0/speed.Value;
        try {Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!); File.WriteAllText(settingsPath,duration.ToString());} catch { }
        steps=Plan.Build(text.Text.Replace("\r\n","\n").Replace("\r","\n"),mistakes.Checked);index=0;resumeAt=DateTime.MinValue;
        counting=true;countdownEnd=DateTime.UtcNow.AddSeconds(5);start.Enabled=false;status.Text="Click the destination text field. Starting in 5 seconds…";
    }
    void Tick() {
        if(!(counting||running))return;
        if(Native.Down(27)){StopTyping();return;}
        var now=DateTime.UtcNow;
        if(counting){
            if(now<countdownEnd){status.Text=$"Click the destination text field. Starting in {(int)Math.Ceiling((countdownEnd-now).TotalSeconds)} seconds…";return;}
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(),out targetPID);
            if(targetPID==0||targetPID==Environment.ProcessId){StopTyping("Select another app and its text field during the countdown.");return;}
            counting=false;running=true;nextTick=now;status.Text="Typing into selected app. Escape stops typing.";
        }
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(),out uint currentPID);
        if(currentPID!=targetPID){StopTyping("Stopped because the destination app changed.");return;}
        if(new[]{16,17,18,91,92}.Any(Native.Down))return;
        if(now<resumeAt){if(sentenceWaiting)status.Text=$"Sentence pause: {(int)Math.Ceiling((resumeAt-now).TotalSeconds)} seconds remaining. Escape stops typing.";return;}
        if(sentenceWaiting){sentenceWaiting=false;status.Text="Typing… Escape stops typing.";}
        if(now<nextTick)return;
        if(index>=steps.Count){StopTyping("Finished typing.");return;}
        var step=steps[index];nextTick=now.AddSeconds(interval);
        if(step.SentencePause){sentenceWaiting=sentenceDuration>0;resumeAt=now.AddSeconds(sentenceDuration);index++;return;}
        if(step.CorrectionPause){resumeAt=now.AddSeconds(0.35);index++;return;}
        if(step.Text=="\n"||step.Text=="\t"){
            if(!allowKeys.Checked){StopTyping("Stopped at a line break or tab to avoid submitting a form. Enable line breaks and tabs if desired.");return;}
            step=new Step(Key:step.Text=="\n"?13:9);
        }
        if(!Native.Send(step)){StopTyping("Windows blocked keyboard input. Try a destination app running without administrator privileges.");return;}
        index++;
    }
}
static class Program {
    [STAThread] static void Main() { ApplicationConfiguration.Initialize(); Application.Run(new MainForm()); }
}
