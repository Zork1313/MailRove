using MailRove.Models;

namespace MailRove.Filtering;

/// <summary>
/// Calcola l'elenco delle cartelle da analizzare a partire dall'albero e dalla selezione dell'utente.
/// Regole:
///  - una cartella selezionata esplicitamente è sempre inclusa;
///  - nella discesa ricorsiva (sottocartelle o "tutte le cartelle") le cartelle speciali escluse
///    vengono saltate insieme al loro sottoalbero;
///  - ogni cartella compare una sola volta.
/// </summary>
public static class FolderSelectionResolver
{
    public static IReadOnlyList<FolderScanTarget> Resolve(IEnumerable<FolderNode> roots, FolderSelection selection)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(selection);

        var excluded = new HashSet<SpecialFolderKind>(selection.ExcludedSpecialFolders ?? new List<SpecialFolderKind>());
        var result = new List<FolderScanTarget>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rootList = roots.ToList();

        void Add(FolderNode n)
        {
            if (seen.Add(n.Key)) result.Add(new FolderScanTarget(n.EntryId, n.StoreId, n.Path));
        }

        void Descend(FolderNode n)
        {
            foreach (var child in n.Children)
            {
                if (excluded.Contains(child.Kind)) continue;
                Add(child);
                Descend(child);
            }
        }

        if (selection.AllFolders)
        {
            foreach (var root in rootList)
            {
                if (excluded.Contains(root.Kind)) continue;
                Add(root);
                Descend(root);
            }
            return result;
        }

        var index = new Dictionary<string, FolderNode>(StringComparer.OrdinalIgnoreCase);
        var byPath = new Dictionary<string, FolderNode>(StringComparer.OrdinalIgnoreCase);
        void IndexAll(FolderNode n)
        {
            index.TryAdd(n.Key, n);
            byPath.TryAdd(n.Path, n);
            foreach (var c in n.Children) IndexAll(c);
        }
        foreach (var r in rootList) IndexAll(r);

        foreach (var sel in selection.SelectedFolders ?? new List<FolderRef>())
        {
            if (!index.TryGetValue(sel.StoreId + "|" + sel.EntryId, out var node) &&
                !byPath.TryGetValue(sel.Path ?? string.Empty, out node))
                continue; // cartella non più presente

            Add(node);
            if (selection.IncludeSubfolders) Descend(node);
        }
        return result;
    }
}
