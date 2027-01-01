using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using SI.Bindable;
using SI.Core;
using UnityEngine;
using IlList = Il2CppSystem.Collections.Generic.List<SI.Core.TypedValue>;

namespace TreinoVaz;

/// Camada de dados: lê e segura valores no sistema de "bindings" do FM27.
/// Tudo é assíncrono: o jogo entrega os valores alguns frames depois do pedido.
internal static class Dados
{
    public const string Prefixo = "TreinoVaz.";

    static readonly List<(float Em, Action Acao)> timers = new();
    static readonly List<(ulong Chave, Bindings.ValueChangedCallback Cb, float Ate)> escutas = new();
    static readonly List<(ulong Chave, float Ate)> nosSegurados = new();
    static readonly HashSet<Il2CppObjectBase> vivos = new(ReferenceEqualityComparer.Instance);
    static readonly Dictionary<string, IntPtr> metodos = new();
    static int leituras;

    public static BindingSubsystem Sistema => GameSubsystems.Get<BindingSubsystem>();

    public static string NovoEscopo() => $"{Prefixo}R{++leituras}";

    // ---------- relógio ----------
    public static void Depois(float s, Action a) => timers.Add((Time.unscaledTime + s, a));

    public static void Tick()
    {
        float agora = Time.unscaledTime;
        if (timers.Count > 0)
        {
            var prontos = new List<Action>();
            for (int i = timers.Count - 1; i >= 0; i--)
                if (agora >= timers[i].Em) { prontos.Add(timers[i].Acao); timers.RemoveAt(i); }
            for (int i = prontos.Count - 1; i >= 0; i--)
            {
                try { prontos[i](); }
                catch (Exception e) { Plugin.Log.LogWarning($"[Treino] {e.GetType().Name}: {e.Message}\n{e.StackTrace}"); }
            }
        }
        int soltos = 0;
        for (int i = escutas.Count - 1; i >= 0 && soltos < 80; i--)
        {
            if (agora <= escutas[i].Ate) continue;
            var (chave, cb, _) = escutas[i];
            escutas.RemoveAt(i); soltos++;
            try { var k = new Bindings.Key(chave); Sistema?.Unbind(ref k, cb); } catch { }      // sem aviso: o ecrã já fechou e levou a ligação
            var cbRef = cb;
            Depois(5f, () => vivos.Remove(cbRef));
        }
        int n = 0;
        while (n < nosSegurados.Count && n < 80 && agora > nosSegurados[n].Ate)
        {
            try { var k = new Bindings.Key(nosSegurados[n].Chave); Sistema?.Remove(ref k); } catch { }      // sem aviso: o nó já não existe
            n++;
        }
        if (n > 0) nosSegurados.RemoveRange(0, n);
    }

    // ---------- chamadas nativas (Bind/Set recebem ReadOnlySpan<char>) ----------
    static IntPtr Metodo(string campo)
    {
        if (metodos.TryGetValue(campo, out var p)) return p;
        var f = typeof(Bindings).GetField(campo, BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new MissingFieldException("Bindings", campo);
        p = (IntPtr)f.GetValue(null);
        if (p == IntPtr.Zero) throw new InvalidOperationException("sem método nativo " + campo);
        return metodos[campo] = p;
    }

    static unsafe ulong Bind(string caminho, Bindings.ValueChangedCallback cb)
    {
        vivos.Add(cb);
        IntPtr txt = Marshal.StringToHGlobalUni(caminho);
        try
        {
            byte* span = stackalloc byte[16];
            *(IntPtr*)span = txt;
            ((int*)span)[2] = caminho.Length;
            IntPtr pcb = IL2CPP.Il2CppObjectBaseToPtrNotNull(cb);
            void** args = stackalloc void*[3];
            args[0] = span; args[1] = (void*)pcb; args[2] = (void*)pcb;
            IntPtr exc = IntPtr.Zero;
            IntPtr r = IL2CPP.il2cpp_runtime_invoke(
                Metodo("NativeMethodInfoPtr_Bind_Public_Key_byref_ReadOnlySpan_1_Char_Object_ValueChangedCallback_0"),
                IL2CPP.Il2CppObjectBaseToPtrNotNull(Sistema), args, ref exc);
            Il2CppException.RaiseExceptionIfNecessary(exc);
            return r == IntPtr.Zero ? 0 : *(ulong*)IL2CPP.il2cpp_object_unbox(r);
        }
        finally { Marshal.FreeHGlobal(txt); }
    }

    /// Põe um valor num caminho nosso (ex.: "TreinoVaz.R3.team") para poder navegar a partir dele.
    public static unsafe void Segurar(string caminho, TypedValue valor, float segundos = 40f)
    {
        if (valor == null) return;
        if (!caminho.StartsWith(Prefixo, StringComparison.Ordinal)) throw new ArgumentException(caminho);
        IntPtr txt = Marshal.StringToHGlobalUni(caminho);
        try
        {
            byte* span = stackalloc byte[16];
            *(IntPtr*)span = txt;
            ((int*)span)[2] = caminho.Length;
            int flags = 0, setFlags = 1;
            void** args = stackalloc void*[4];
            args[0] = span; args[1] = (void*)IL2CPP.Il2CppObjectBaseToPtrNotNull(valor); args[2] = &flags; args[3] = &setFlags;
            IntPtr exc = IntPtr.Zero;
            IntPtr r = IL2CPP.il2cpp_runtime_invoke(
                Metodo("NativeMethodInfoPtr_Set_Public_Key_byref_ReadOnlySpan_1_Char_TypedValue_NodeFlags_SetFlags_0"),
                IL2CPP.Il2CppObjectBaseToPtrNotNull(Sistema), args, ref exc);
            Il2CppException.RaiseExceptionIfNecessary(exc);
            ulong chave = r == IntPtr.Zero ? 0 : *(ulong*)IL2CPP.il2cpp_object_unbox(r);
            if (segundos > 0) nosSegurados.Add((chave, Time.unscaledTime + segundos));
        }
        finally { Marshal.FreeHGlobal(txt); }
    }

    public static void Escutar(string caminho, Action<TypedValue> aoChegar, float segundos)
    {
        Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((_, v) =>
        {
            try { if (v != null && !v.IsNull) aoChegar(TypedValue.CreateCopyFrom(v)); }
            catch (Exception e) { Plugin.Log.LogWarning($"[Treino] valor {caminho}: {e.Message}"); }
        });
        escutas.Add((Bind(caminho, cb), cb, Time.unscaledTime + segundos));
    }

    /// Lê vários caminhos e chama `entao` quando todos chegarem (ou após o limite).
    public static void LerTodos(IReadOnlyList<string> caminhos, Action<Dictionary<string, TypedValue>> entao, float limite = 3f)
    {
        var valores = new Dictionary<string, TypedValue>();
        int ligados = 0;
        float inicio = Time.unscaledTime, ultimaMudanca = inicio;
        int visto = -1, quadros = 0;
        LigarAlguns();

        void LigarAlguns()
        {
            int ate = Math.Min(ligados + 100, caminhos.Count);
            for (; ligados < ate; ligados++)
            {
                string c = caminhos[ligados];
                try { Escutar(c, v => valores[c] = v, limite + 1f); }
                catch (Exception e) { Plugin.Log.LogWarning($"[Treino] bind {c}: {e.Message}"); }
            }
            if (ligados < caminhos.Count) Depois(0f, LigarAlguns);
            else Depois(0f, Conferir);
        }

        void Conferir()
        {
            float agora = Time.unscaledTime;
            if (valores.Count != visto) { visto = valores.Count; ultimaMudanca = agora; quadros = 0; } else quadros++;
            // v1.9.0: com várias leituras ao mesmo tempo um quadro pode demorar; só é "quieto" se o jogo teve 4 quadros para responder
            bool quieto = agora - ultimaMudanca >= 0.3f && quadros >= 4;
            if (valores.Count >= caminhos.Count || quieto || agora - inicio >= limite) entao(valores);
            else Depois(0f, Conferir);
        }
    }

    /// O jogo devolve nomes com um link embutido em base64 na frente ("BAAAA...=Lucas Esquivel").
    /// O bloco termina num texto de dica com o tamanho gravado antes dele; acha o corte exato.
    public static string LimparNome(string bruto)
    {
        // Formato do jogo para nomes com link: \x01<link base64>\x02<nome>\x01
        if (string.IsNullOrEmpty(bruto)) return bruto;
        int a = bruto.IndexOf('\u0002');
        if (a >= 0)
        {
            int b = bruto.IndexOf('\u0001', a + 1);
            return (b > a ? bruto.Substring(a + 1, b - a - 1) : bruto.Substring(a + 1)).Trim();
        }
        return bruto.Trim('\u0001', ' ');
    }

    // ---------- leitura de valores ----------
    public static TypedValue Pegar(Dictionary<string, TypedValue> d, string k) => d.TryGetValue(k, out var v) ? v : null;

    public static string Texto(TypedValue v)
    {
        if (v == null || v.IsNull) return null;
        try { return v.AsString(); } catch { return null; }      // sem aviso: o valor não é texto; quem precisa dele conta-o como vazio e a auditoria acusa
    }

    public static long? Numero(TypedValue v)
        => long.TryParse(Texto(v) ?? "", NumberStyles.Integer, CultureInfo.InvariantCulture, out var r) ? r : null;

    public static double? Decimal(TypedValue v)
        => double.TryParse((Texto(v) ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : null;

    public static bool Verdade(TypedValue v) => Texto(v) == "True";

    public static Record ComoRegistro(TypedValue v)
    {
        if (v == null || v.IsNull) return null;
        var o = v.Get();
        return o == null ? null : o.TryCast<Record>();
    }

    public static IlList ComoLista(TypedValue v)
    {
        if (v == null || v.IsNull) return null;
        var o = v.Get();
        return o == null ? null : o.TryCast<IlList>();
    }

    public static List<TypedValue> Linhas(TypedValue lista)
    {
        var r = new List<TypedValue>();
        var l = ComoLista(lista);
        for (int i = 0; l != null && i < l.Count; i++) r.Add(TypedValue.CreateCopyFrom(l[i]));
        return r;
    }

    /// Lê um identificador dentro de uma referência do jogo (ex.: id da pessoa = campo 1685218662).
    public static long? RefCampo(TypedValue v, uint id)
    {
        if (v == null || v.IsNull) return null;
        var r = v.Get()?.TryCast<SI.Interop.InteropReference>();
        var ids = r?.m_id;
        for (int i = 0; ids != null && i < ids.Count; i++)
            if (ids[i].ID == id) return ids[i].Value;
        return null;
    }

    public static TypedValue Campo(TypedValue v, uint id)
    {
        var rec = ComoRegistro(v);
        if (rec == null) return null;
        var e = rec.GetEnumerator();
        while (e.MoveNext()) if (e.Current.Key == id) return e.Current.Value;
        return null;
    }

    static readonly Dictionary<uint, string> nomesCampo = new();
    public static string NomeCampo(uint id)
    {
        if (nomesCampo.TryGetValue(id, out var n)) return n;
        try { n = SI.Bindable.Reference.Core.PropertyIdentifierSet.Instance.GetInfo(new SI.Bindable.Reference.Core.PropertyID(id))?.Name; } catch { }      // sem aviso: fica sem nome, só serve para diagnóstico
        return nomesCampo[id] = string.IsNullOrEmpty(n) ? id.ToString() : n;
    }

    /// Campo de um registro pelo nome (ex.: "ActionResponseValue").
    public static TypedValue CampoN(Record rec, string nome)
    {
        if (rec == null) return null;
        var e = rec.GetEnumerator();
        while (e.MoveNext()) if (string.Equals(NomeCampo(e.Current.Key), nome, StringComparison.OrdinalIgnoreCase)) return e.Current.Value;
        return null;
    }
    public static TypedValue CampoN(TypedValue v, string nome) => CampoN(ComoRegistro(v), nome);

    public static IEnumerable<Record> Registros(TypedValue lista)
    {
        var l = ComoLista(lista);
        for (int i = 0; l != null && i < l.Count; i++) { var r = ComoRegistro(l[i]); if (r != null) yield return r; }
    }

    /// Descreve um valor para o arquivo de diagnóstico (registros viram {id=valor,...}).
    public static string Descrever(TypedValue v, int prof = 0)
    {
        if (v == null || v.IsNull) return "∅";
        var rec = ComoRegistro(v);
        if (rec != null && prof < 3)
        {
            var partes = new List<string>();
            var e = rec.GetEnumerator();
            while (e.MoveNext()) partes.Add($"{e.Current.Key}={Descrever(e.Current.Value, prof + 1)}");
            return "{" + string.Join(", ", partes) + "}";
        }
        var lista = ComoLista(v);
        if (lista != null && prof < 3)
        {
            var partes = new List<string>();
            for (int i = 0; i < lista.Count && i < 40; i++) partes.Add(Descrever(lista[i], prof + 1));
            return "[" + string.Join(" | ", partes) + "]";
        }
        string t = Texto(v) ?? "?";
        return t.Replace('\n', ' ').Replace('\t', ' ');
    }
}
