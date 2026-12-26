using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FM.GamePlugin;
using FM.UI;
using SI.Bindable;
using SI.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TreinoVaz;

/// v1.18.0: grava o jogo por cima do save aberto (pedido do usuário em 26/12/2026), pelo mesmo comando do atalho de gravar.
/// Só conta como gravado quando o ficheiro muda no disco. O jogo guarda sozinho a cópia do save anterior.
internal static class Gravador
{
    static readonly HashSet<int> tentados = new();
    public static bool AGravar { get; private set; }
    static int forma = -1;
    static string Ficheiro => Path.Combine(Plugin.Pasta, "gravar-forma.txt");

    static DateOnly? D(string s) => DateOnly.TryParseExact((s ?? "").Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// Porque é que hoje se deve gravar (null = não é preciso). Nunca num save mais antigo do que o último que li.
    public static string Motivo(int hoje, int diasSemana)
    {
        if (AGravar || tentados.Contains(hoje) || D(Escalacao.Data) is not DateOnly ult || hoje <= ult.DayNumber) return null;
        if (hoje - ult.DayNumber > 60) return null;      // deve ser outra carreira
        try
        {
            string f = Path.Combine(Plugin.Pasta, "escalacao-jogos.txt");
            if (File.Exists(f) && File.ReadAllLines(f, Encoding.UTF8).Skip(1).Any(l => D(l)?.DayNumber == hoje)) return "dia de jogo";
        }
        catch { }
        return hoje - ult.DayNumber >= diasSemana ? "uma vez por semana" : null;
    }

    /// O save lido é deste clube? (protege outras carreiras)
    public static bool MesmoClube(string equipa)
    {
        try
        {
            var n = File.ReadLines(Path.Combine(Plugin.Pasta, "escalacao-jogos.txt"), Encoding.UTF8).First().Split('\t');
            return !string.IsNullOrWhiteSpace(equipa) && n.Any(x => string.Equals(x.Trim(), equipa.Trim(), StringComparison.OrdinalIgnoreCase));
        }
        catch { return false; }
    }

    static SaveGameHandlerModule Modulo()
    {
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<SaveGameHandlerModule>()))
            if (o.TryCast<SaveGameHandlerModule>() is SaveGameHandlerModule m && m.m_saveGameCallback != null) return m;
        return null;
    }

    /// null = pode gravar agora.
    public static string Impede()
    {
        if (Partida.Impede() is string p) return p;
        try { var m = Modulo(); return m == null ? "não achei o comando de gravar" : m.m_canSave ? null : "o jogo não deixa gravar agora"; }
        catch (Exception e) { return "não consegui ver se dá para gravar: " + e.Message; }
    }

    public static void Gravar(int hoje, Action<string> fim)
    {
        if (AGravar) return;
        AGravar = true; tentados.Add(hoje);
        if (forma < 0) try { if (File.Exists(Ficheiro)) int.TryParse(File.ReadAllText(Ficheiro), out forma); } catch { }
        long antes = Escalacao.SaveMaisRecente();
        var ordem = forma >= 0 ? new[] { forma } : new[] { 0, 1 };
        Tentar(0);

        void Tentar(int k)
        {
            if (k >= ordem.Length) { AGravar = false; fim("não consegui gravar"); return; }
            if (k > 0 && Impede() is string mau) { AGravar = false; fim(mau); return; }
            try
            {
                Plugin.Log.LogInfo("[Treino] gravar: forma " + ordem[k]);
                if (ordem[k] == 0) Modulo().OnSaveGameInput(default(InputAction.CallbackContext));
                else
                {
                    var ev = EventBase<SaveGameEvent>.GetPooled();
                    ev.IsSaveAs = false;
                    GameSubsystems.Get<EventSubsystem>().SendEvent(ev);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Treino] gravar, forma {ordem[k]}: {e.Message}"); Tentar(k + 1); return; }
            float limite = Time.unscaledTime + (forma >= 0 ? 90f : 30f);
            Dados.Depois(1f, Ver);

            void Ver()
            {
                long agora = Escalacao.SaveMaisRecente();
                if (agora > antes)
                {
                    forma = ordem[k]; try { File.WriteAllText(Ficheiro, forma.ToString()); } catch { }
                    AGravar = false; fim(null); return;
                }
                if (Time.unscaledTime < limite) { Dados.Depois(1f, Ver); return; }
                Tentar(k + 1);
            }
        }
    }
}
