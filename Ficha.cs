using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using FM.UI;
using SI.Bindable;
using SI.Core;
using SI.Interop;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// v1.11.0: abre a ficha de um jogador da lista. Envia ao jogo o mesmo evento de quando o usuário clica num nome.
/// Só navega: não mexe no jogador nem no save.
internal static class Ficha
{
    const uint CampoPessoa = 1685218662u;

    static bool ocupada;

    /// `id` = número interno da pessoa. Antes de abrir lê o nome no jogo: se não for o esperado, não abre nada.
    /// v1.11.1: copia o formato da referência de um jogador do próprio clube (que o jogo já aceita) e troca só o número.
    public static void Abrir(long id, string nome, Action<string> fim)
    {
        if (id <= 0) { fim("a lista é antiga: clica em \"Atualizar sugestoes\""); return; }
        if (ocupada) return;
        ocupada = true;
        Action<string> acabar = e => { ocupada = false; fim(e); };
        Leitor.Equipes(l =>
        {
            var eq = l.FirstOrDefault(x => x.Principal) ?? l.FirstOrDefault();
            if (eq == null) { acabar("ainda não há clube carregado"); return; }
            string q = NovoEscopo();
            Segurar(q + ".team", eq.Ref);
            LerTodos(new[] { q + ".team.PlayersAvailableForTraining" }, v =>
            {
                try { Tentar(id, nome, Linhas(Pegar(v, q + ".team.PlayersAvailableForTraining")).FirstOrDefault(), acabar); }
                catch (Exception e) { Plugin.Log.LogError("[Treino] ficha: " + e); acabar("o jogo não aceitou o pedido"); }
            });
        });
    }

    static void Tentar(long id, string nome, TypedValue modelo, Action<string> fim)
    {
        var pares = new List<(uint Id, int Valor)>();
        var m = modelo?.Get()?.TryCast<InteropReference>();
        for (int i = 0; m?.m_id != null && i < m.m_id.Count; i++) pares.Add((m.m_id[i].ID, m.m_id[i].Value));
        int idModelo = pares.FirstOrDefault(p => p.Id == CampoPessoa).Valor;
        Plugin.Log.LogInfo($"[Treino] ficha: modelo {m?.GetIl2CppType()?.FullName} [{string.Join(", ", pares.Select(p => p.Id + "=" + p.Valor))}]; quero {nome} = {id}");

        var formas = new List<(string Nome, TypedValue Ref, bool Controlo)>();
        void Juntar(string n, Func<PersonReference> criar, bool controlo = false)
        { try { formas.Add((n, TypedValue.Create<PersonReference>(criar()), controlo)); } catch (Exception e) { Plugin.Log.LogWarning($"[Treino] ficha, forma {n}: {e.Message}"); } }
        PersonReference Copia(int quem)
        {
            var ids = new Il2CppSystem.Collections.Generic.List<InteropReference.Pair>();
            foreach (var p in pares) ids.Add(new InteropReference.Pair(p.Id, p.Id == CampoPessoa ? quem : p.Valor));
            return new PersonReference(ids);
        }
        if (idModelo != 0)
        {
            Juntar("copia", () => Copia((int)id));
            Juntar("controlo", () => Copia(idModelo), true);   // o jogador do clube, refeito: se este falhar, o defeito é meu
        }
        Juntar("indice", () => new PersonReference((int)(id & 0xFFFFFF)));

        string q = NovoEscopo();
        var lidos = new string[formas.Count];
        for (int i = 0; i < formas.Count; i++)
        {
            int n = i;
            Segurar($"{q}.P{n}", formas[n].Ref);
            foreach (var campo in new[] { "Name", "FullName" })
                try { Escutar($"{q}.P{n}.{campo}", x => { var t = LimparNome(Texto(x)); if (!string.IsNullOrWhiteSpace(t) && (lidos[n] == null || MesmoNome(t, nome))) lidos[n] = t; }, 6f); }
                catch (Exception e) { Plugin.Log.LogWarning($"[Treino] ficha, forma {formas[n].Nome}.{campo}: {e.Message}"); }
        }
        float limite = UnityEngine.Time.unscaledTime + 5f;
        Dados.Depois(0.1f, Ver);

        void Ver()
        {
            int boa = Enumerable.Range(0, formas.Count).Where(i => !formas[i].Controlo && lidos[i] != null && MesmoNome(lidos[i], nome)).DefaultIfEmpty(-1).First();
            if (boa < 0 && UnityEngine.Time.unscaledTime < limite) { Dados.Depois(0.1f, Ver); return; }
            Plugin.Log.LogInfo("[Treino] ficha: respostas " + string.Join("; ", formas.Select((f, i) => $"{f.Nome}={lidos[i] ?? "(nada)"}")));
            if (boa < 0)
            {
                var outro = Enumerable.Range(0, formas.Count).Where(i => !formas[i].Controlo && lidos[i] != null).Select(i => lidos[i]).FirstOrDefault();
                fim(outro == null ? "o jogo não respondeu com o nome dele" : $"o número já é de outro jogador ({outro}): clica em \"Atualizar sugestoes\"");
                return;
            }
            try
            {
                var ev = EventBase<EmbeddedDataClickedEvent>.GetPooled();
                ev.Record = EmbeddedDataClickedEvent.PackValueInRecordForEvent(formas[boa].Ref);
                GameSubsystems.Get<EventSubsystem>().SendEvent(ev);
                Plugin.Log.LogInfo($"[Treino] ficha: pedi ao jogo para abrir {lidos[boa]} (forma {formas[boa].Nome})");
                fim(null);
            }
            catch (Exception e) { Plugin.Log.LogError("[Treino] ficha: " + e); fim("o jogo não abriu a ficha"); }
        }
    }

    static string[] Partes(string s) => new string(s.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray())
        .ToLowerInvariant().Split(new[] { ' ', '-', '.', '\'' }, StringSplitOptions.RemoveEmptyEntries);

    /// O jogo pode mostrar a alcunha ou o nome curto: basta uma palavra em comum (3+ letras, ou o nome todo).
    static bool MesmoNome(string a, string b)
    {
        var x = Partes(a); var y = Partes(b);
        return x.SequenceEqual(y) || x.Where(p => p.Length >= 3).Intersect(y).Any();
    }
}
