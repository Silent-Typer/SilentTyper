namespace SilentTyper.TargetHarness;

internal sealed class TargetForm : Form
{
    internal TargetForm()
    {
        Text = "SilentTyper Integration Target";
        Width = 720;
        Height = 420;
        StartPosition = FormStartPosition.CenterScreen;

        var label = new Label
        {
            Text = "Integration target — received text",
            Dock = DockStyle.Top,
            Height = 42,
            Padding = new Padding(12, 12, 0, 0),
            Font = new Font("Segoe UI", 11, FontStyle.Bold)
        };
        var editor = new TextBox
        {
            Name = "IntegrationEditor",
            AccessibleName = "Integration editor",
            Multiline = true,
            AcceptsTab = true,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 14),
            ScrollBars = ScrollBars.Vertical
        };

        Controls.Add(editor);
        Controls.Add(label);
        var outputPath = Environment.GetEnvironmentVariable("SILENTTYPER_E2E_OUTPUT");
        if (!string.IsNullOrWhiteSpace(outputPath))
        {
            var eventPath = outputPath + ".events";
            void RecordHandleEvent(string value)
            {
                File.AppendAllText(eventPath, $"{DateTimeOffset.Now:O} {value} form=0x{Handle.ToInt64():X} editor=0x{editor.Handle.ToInt64():X}{Environment.NewLine}");
            }

            HandleCreated += (_, _) => RecordHandleEvent("Form HandleCreated");
            HandleDestroyed += (_, _) => RecordHandleEvent("Form HandleDestroyed");
            editor.HandleCreated += (_, _) => RecordHandleEvent("Editor HandleCreated");
            editor.HandleDestroyed += (_, _) => RecordHandleEvent("Editor HandleDestroyed");
            editor.Enter += (_, _) => RecordHandleEvent("Editor Enter");
            editor.Leave += (_, _) => RecordHandleEvent("Editor Leave");
            Activated += (_, _) => RecordHandleEvent("Form Activated");
            Deactivate += (_, _) => RecordHandleEvent("Form Deactivate");
            editor.KeyDown += (_, eventArgs) =>
            {
                if (eventArgs.KeyCode == Keys.S) RecordHandleEvent("Editor S KeyDown");
            };
            editor.KeyPress += (_, eventArgs) =>
            {
                if (eventArgs.KeyChar is 's' or 'S') RecordHandleEvent("Editor S KeyPress");
            };
            editor.KeyUp += (_, eventArgs) =>
            {
                if (eventArgs.KeyCode == Keys.S) RecordHandleEvent("Editor S KeyUp");
            };

        }

        Shown += (_, _) =>
        {
            editor.Focus();
        };
        Activated += (_, _) => editor.Focus();
    }
}
