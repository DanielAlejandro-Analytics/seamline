using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Only display strings are localized. Paths, model names and serialized settings stay stable.
static class L
{
    internal static readonly string[] Codes = { "es", "en", "pt", "hi" };
    internal static readonly string[] Names = { "Español", "English", "Português (Brasil)", "हिन्दी" };
    static readonly string FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "idioma.txt");
    static readonly Dictionary<string,string> Strings = new Dictionary<string,string>(StringComparer.Ordinal);
    internal static readonly string Current;
    internal static string Selected { get; private set; }

    static L()
    {
        Current = Selected = Read();
        int i = Array.IndexOf(Codes, Current);
        using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Languages.tsv")))
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                var cells = line.Split('\t');
                Strings.Add(Decode(cells[0]), Decode(cells[i]));
            }
        }
    }

    static string Decode(string s) { return s.Replace("\\r", "\r").Replace("\\n", "\n"); }

    internal static string DefaultCode(string windows, bool upgrading)
    {
        if (upgrading) return "es";
        return Array.IndexOf(Codes, windows) >= 0 ? windows : "en";
    }

    internal static string Read()
    {
        try
        {
            if (File.Exists(FileName))
            {
                string code = File.ReadAllText(FileName).Trim();
                if (Array.IndexOf(Codes, code) >= 0) return code;
            }
        }
        catch (IOException) {}
        catch (UnauthorizedAccessException) {}
        return DefaultCode(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
            File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ajustes.txt")));
    }

    // Remember a fresh install's detected language before ajustes.txt is created.
    internal static void RememberDefault()
    {
        if (File.Exists(FileName) || Current == "es") return;
        try { Save(Current); }
        catch (IOException) {}
        catch (UnauthorizedAccessException) {}
    }

    internal static void Save(string code)
    {
        if (Array.IndexOf(Codes, code) < 0) throw new ArgumentException("code");
        var tmp = FileName + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(tmp, code);
            if (File.Exists(FileName)) File.Replace(tmp, FileName, null);
            else File.Move(tmp, FileName);
            Selected = code;
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    internal static string T(string text)
    {
        string result;
        if (Strings.TryGetValue(text, out result)) return result;
#if REGRESSION
        throw new InvalidOperationException("Missing translation: " + text);
#else
        return text;
#endif
    }
}

partial class MainForm
{
    public bool RestartForLanguage { get; private set; }
    ToolStripMenuItem LanguageMenu()
    {
        var item = new ToolStripMenuItem(L.T("Idioma"));
        item.DropDown.Renderer = new MenuRenderer();
        item.DropDown.Font = Font;
        item.DropDown.Opened += delegate { UI.RoundCorners(item.DropDown); };
        for (int i = 0; i < L.Codes.Length; ++i)
        {
            string code = L.Codes[i];
            var option = new ToolStripMenuItem(L.Names[i]) { Checked = code == L.Selected };
            option.Click += delegate { SelectLanguage(code); };
            item.DropDownItems.Add(option);
        }
        return item;
    }

    void SelectLanguage(string code)
    {
        if (code == L.Selected) return;
        try { L.Save(code); }
        catch (Exception ex)
        {
            if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
            MessageBox.Show(this, L.T("No se pudo guardar el idioma.") + "\n" + ex.Message, Text,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (code == L.Current) return;
        if (enhancing || scheduling)
        {
            MessageBox.Show(this, L.T("El idioma cambiará la próxima vez que abras Duo fondos."), Text);
            return;
        }
        if (MessageBox.Show(this, L.T("¿Reiniciar Duo fondos ahora para cambiar el idioma? Se cerrará la vista previa actual. Si eliges No, el cambio se aplicará al volver a abrir la aplicación."),
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        RestartForLanguage = true;
        BeginInvoke((Action)Close);
    }
}
