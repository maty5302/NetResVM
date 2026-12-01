using BusinessLayer.DTOs;

namespace BusinessLayer.Services
{
    /// <summary>
    /// Platformově nezávislý stavitel vizuální topologie laboratoře (<see cref="LabTopologyDTO"/>).
    /// Sjednocuje klasifikaci uzlů, barevné schéma, zkracování názvů rozhraní, výpočet souřadnic spojů
    /// (včetně rozestupu paralelních linek a automatického rozložení při chybějících souřadnicích) a výpočet SVG <c>viewBox</c>
    /// pro všechny virtualizační platformy (Cisco CML, EVE-NG i jakékoli budoucí adaptéry).
    /// </summary>
    public static class LabTopologyBuilder
    {
        private const int PaddingLeft = 110;
        private const int PaddingRight = 110;
        private const int PaddingTop = 90;
        private const int PaddingBottom = 130;
        private const int MinCanvasWidth = 450;
        private const int MinCanvasHeight = 320;
        private const double ParallelLinkSpacing = 16.0;

        /// <summary>
        /// Sestaví hotový <see cref="LabTopologyDTO"/> ze seznamu surových uzlů a spojů dodaných libovolným platformním adaptérem.
        /// </summary>
        /// <param name="nodes">Vstupní uzly (zařízení, sítě, cloudy).</param>
        /// <param name="links">Vstupní spoje mezi uzly.</param>
        /// <returns>Připravená topologie pro vykreslení v SVG, nebo <see langword="null"/> pokud neexistuje žádný uzel.</returns>
        public static LabTopologyDTO? Build(
            IEnumerable<TopologyNodeInput>? nodes,
            IEnumerable<TopologyLinkInput>? links)
        {
            if (nodes == null)
                return null;

            var uniqueNodes = new List<TopologyNodeInput>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var node in nodes)
            {
                if (node == null || string.IsNullOrWhiteSpace(node.Id))
                    continue;

                if (seenIds.Add(node.Id))
                    uniqueNodes.Add(node);
            }

            if (uniqueNodes.Count == 0)
                return null;

            // Pokud platforma nedodá souřadnice (všechny uzly leží na jednom bodě, typicky 0,0),
            // rozložíme je automaticky do přehledné mřížky.
            bool needsAutoLayout = uniqueNodes.Count > 1 && uniqueNodes.All(n =>
                (int)Math.Round(n.X) == (int)Math.Round(uniqueNodes[0].X) &&
                (int)Math.Round(n.Y) == (int)Math.Round(uniqueNodes[0].Y));

            int gridColumns = needsAutoLayout ? (int)Math.Ceiling(Math.Sqrt(uniqueNodes.Count)) : 1;

            var topology = new LabTopologyDTO();

            for (int i = 0; i < uniqueNodes.Count; i++)
            {
                var input = uniqueNodes[i];
                string state = NormalizeState(input.State);
                var (category, color) = !string.IsNullOrWhiteSpace(input.CategoryOverride)
                    ? (input.CategoryOverride.Trim().ToLowerInvariant(), GetColorForCategory(input.CategoryOverride))
                    : ClassifyNode(input.NodeDefinition, input.TypeHint);

                int x = needsAutoLayout ? (i % gridColumns) * 220 : (int)Math.Round(input.X);
                int y = needsAutoLayout ? (i / gridColumns) * 170 : (int)Math.Round(input.Y);

                topology.Nodes.Add(new TopologyNodeDTO
                {
                    Id = input.Id,
                    Label = string.IsNullOrWhiteSpace(input.Label) ? input.Id : input.Label,
                    NodeDefinition = input.NodeDefinition ?? string.Empty,
                    State = state,
                    X = x,
                    Y = y,
                    Category = category,
                    Color = color,
                    StatusColor = GetStatusColor(state)
                });
            }

            var nodeById = topology.Nodes.ToDictionary(n => n.Id, StringComparer.OrdinalIgnoreCase);

            // Příprava a deduplikace platných spojů
            var validLinks = new List<(string Id, TopologyNodeDTO Src, TopologyNodeDTO Dst, string SrcLabel, string DstLabel, string PairKey)>();
            var seenLinkKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (links != null)
            {
                int linkIndex = 0;
                foreach (var link in links)
                {
                    if (link == null ||
                        string.IsNullOrWhiteSpace(link.SourceNodeId) ||
                        string.IsNullOrWhiteSpace(link.TargetNodeId))
                        continue;

                    if (string.Equals(link.SourceNodeId, link.TargetNodeId, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (!nodeById.TryGetValue(link.SourceNodeId, out var srcNode) ||
                        !nodeById.TryGetValue(link.TargetNodeId, out var dstNode))
                        continue;

                    string srcLabel = ShortenInterfaceName(link.SourceInterfaceLabel);
                    string dstLabel = ShortenInterfaceName(link.TargetInterfaceLabel);

                    // Kanonický klíč pro deduplikaci (A->B se stejnými porty je totožné s B->A)
                    bool swapOrder = string.Compare(srcNode.Id, dstNode.Id, StringComparison.OrdinalIgnoreCase) > 0;
                    string canonicalPair = swapOrder ? $"{dstNode.Id}|{srcNode.Id}" : $"{srcNode.Id}|{dstNode.Id}";
                    string dedupKey = swapOrder
                        ? $"{dstNode.Id}:{dstLabel}|{srcNode.Id}:{srcLabel}"
                        : $"{srcNode.Id}:{srcLabel}|{dstNode.Id}:{dstLabel}";

                    if (!seenLinkKeys.Add(dedupKey))
                        continue;

                    string id = string.IsNullOrWhiteSpace(link.Id) ? $"l{linkIndex}" : link.Id;
                    linkIndex++;

                    validLinks.Add((id, srcNode, dstNode, srcLabel, dstLabel, canonicalPair));
                }
            }

            // Výpočet souřadnic spojů (s kolmým posunem pro paralelní spoje mezi stejnou dvojicí uzlů)
            foreach (var group in validLinks.GroupBy(l => l.PairKey, StringComparer.OrdinalIgnoreCase))
            {
                var items = group.ToList();
                int count = items.Count;

                // Kanonický směrový vektor od prvního k druhému uzlu páru (pro konzistentní kolmý posun)
                var first = items[0];
                bool firstSwapped = string.Compare(first.Src.Id, first.Dst.Id, StringComparison.OrdinalIgnoreCase) > 0;
                var canonA = firstSwapped ? first.Dst : first.Src;
                var canonB = firstSwapped ? first.Src : first.Dst;

                double cdx = canonB.X - canonA.X;
                double cdy = canonB.Y - canonA.Y;
                double length = Math.Sqrt(cdx * cdx + cdy * cdy);
                double perpX = length > 0.001 ? -cdy / length : 0.0;
                double perpY = length > 0.001 ? cdx / length : 0.0;

                for (int i = 0; i < count; i++)
                {
                    var item = items[i];
                    double offset = count > 1 ? (i - (count - 1) / 2.0) * ParallelLinkSpacing : 0.0;
                    int ox = (int)Math.Round(perpX * offset);
                    int oy = (int)Math.Round(perpY * offset);

                    int x1 = item.Src.X + ox;
                    int y1 = item.Src.Y + oy;
                    int x2 = item.Dst.X + ox;
                    int y2 = item.Dst.Y + oy;
                    int dx = x2 - x1;
                    int dy = y2 - y1;

                    topology.Links.Add(new TopologyLinkDTO
                    {
                        Id = item.Id,
                        SourceNodeId = item.Src.Id,
                        TargetNodeId = item.Dst.Id,
                        SourceInterfaceLabel = item.SrcLabel,
                        TargetInterfaceLabel = item.DstLabel,
                        X1 = x1,
                        Y1 = y1,
                        X2 = x2,
                        Y2 = y2,
                        SourceLabelX = x1 + (int)Math.Round(dx * 0.28),
                        SourceLabelY = y1 + (int)Math.Round(dy * 0.28),
                        TargetLabelX = x1 + (int)Math.Round(dx * 0.72),
                        TargetLabelY = y1 + (int)Math.Round(dy * 0.72)
                    });
                }
            }

            // Výpočet SVG viewBoxu podle min/max souřadnic uzlů
            int minX = topology.Nodes.Min(n => n.X) - PaddingLeft;
            int maxX = topology.Nodes.Max(n => n.X) + PaddingRight;
            int minY = topology.Nodes.Min(n => n.Y) - PaddingTop;
            int maxY = topology.Nodes.Max(n => n.Y) + PaddingBottom;

            int width = Math.Max(MinCanvasWidth, maxX - minX);
            int height = Math.Max(MinCanvasHeight, maxY - minY);
            int centerX = (minX + maxX) / 2;
            int centerY = (minY + maxY) / 2;

            topology.ViewBox = $"{centerX - width / 2} {centerY - height / 2} {width} {height}";
            return topology;
        }

        /// <summary>
        /// Normalizuje textový stav uzlu napříč platformami.
        /// </summary>
        public static string NormalizeState(string? state)
        {
            if (string.IsNullOrWhiteSpace(state))
                return "STOPPED";

            string trimmed = state.Trim();
            if (trimmed.Equals("DEFINED_ON_CORE", StringComparison.OrdinalIgnoreCase))
                return "STOPPED";

            return trimmed.ToUpperInvariant();
        }

        /// <summary>
        /// Určí barvu stavového indikátoru podle normalizovaného stavu uzlu.
        /// </summary>
        public static string GetStatusColor(string? state)
        {
            string normalized = NormalizeState(state);
            if (normalized == "NETWORK" || normalized == "PASSIVE")
                return string.Empty;

            bool isRunning = normalized == "STARTED"
                          || normalized == "BOOTED"
                          || normalized == "RUNNING"
                          || normalized == "UP"
                          || normalized == "ONLINE";

            return isRunning ? "#22c55e" : "#ef4444";
        }

        /// <summary>
        /// Určí kategorii a barvu uzlu podle definice zařízení a volitelné nápovědy (např. ikony či image v EVE-NG/PNETLab).
        /// </summary>
        public static (string Category, string Color) ClassifyNode(string? nodeDefinition, string? typeHint = null)
        {
            string combined = $"{nodeDefinition ?? string.Empty} {typeHint ?? string.Empty}".ToLowerInvariant();

            if (combined.Contains("asa") || combined.Contains("ftd") || combined.Contains("firewall")
                || combined.Contains("paloalto") || combined.Contains("panos") || combined.Contains("fortinet")
                || combined.Contains("fortigate") || combined.Contains("pfsense") || combined.Contains("opnsense")
                || combined.Contains("checkpoint") || combined.Contains("vsrx") || combined.Contains("firepower")
                || combined.Contains("sophos"))
                return ("firewall", GetColorForCategory("firewall"));

            if (combined.Contains("switch") || combined.Contains("iosvl2") || combined.Contains("viosl2")
                || combined.Contains("nxos") || combined.Contains("cat9") || combined.Contains("veos")
                || combined.Contains("ceos") || combined.Contains("arista") || combined.Contains("cumulus")
                || combined.Contains("exos") || combined.Contains("ovs") || combined.Contains("l2-")
                || combined.Contains("_l2"))
                return ("switch", GetColorForCategory("switch"));

            if (combined.Contains("router") || combined.Contains("iosv") || combined.Contains("vios")
                || combined.Contains("csr1000") || combined.Contains("cat8000") || combined.Contains("iosxr")
                || combined.Contains("xrv") || combined.Contains("mikrotik") || combined.Contains("vyos")
                || combined.Contains("dynamips") || HasTokenPrefix(combined, "iol"))
                return ("router", GetColorForCategory("router"));

            if (combined.Contains("external") || combined.Contains("cloud") || combined.Contains("pnet")
                || combined.Contains("internet") || HasTokenPrefix(combined, "wan") || HasTokenPrefix(combined, "nat"))
                return ("cloud", GetColorForCategory("cloud"));

            if (combined.Contains("bridge") || HasTokenPrefix(combined, "hub") || combined.Contains("lan.png"))
                return ("network", GetColorForCategory("network"));

            if (combined.Contains("server") || combined.Contains("desktop") || combined.Contains("chrome")
                || combined.Contains("alpine") || combined.Contains("ubuntu") || combined.Contains("linux")
                || combined.Contains("trex") || combined.Contains("vpcs") || combined.Contains("vpc")
                || combined.Contains("windows") || combined.Contains("win7") || combined.Contains("win10")
                || combined.Contains("win11") || combined.Contains("winserver") || combined.Contains("debian")
                || combined.Contains("centos") || combined.Contains("fedora") || combined.Contains("kali")
                || combined.Contains("docker") || combined.Contains("host") || combined.Contains("client")
                || combined.Contains("pc.png") || combined.Contains("tinycore"))
                return ("host", GetColorForCategory("host"));

            return ("router", GetColorForCategory("router"));
        }

        /// <summary>
        /// Vrátí výchozí barvu uzlu pro danou kategorii.
        /// </summary>
        public static string GetColorForCategory(string? category)
        {
            return (category ?? string.Empty).Trim().ToLowerInvariant() switch
            {
                "switch" => "#0284c7",
                "firewall" => "#dc2626",
                "cloud" => "#7c3aed",
                "network" => "#0d9488",
                "host" => "#475569",
                _ => "#0369a1"
            };
        }

        /// <summary>
        /// Zkrátí běžné názvy síťových rozhraní pro přehledné zobrazení v SVG diagramu.
        /// </summary>
        public static string ShortenInterfaceName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return string.Empty;

            return name.Trim()
                .Replace("TenGigabitEthernet", "Te", StringComparison.OrdinalIgnoreCase)
                .Replace("GigabitEthernet", "Gi", StringComparison.OrdinalIgnoreCase)
                .Replace("FastEthernet", "Fa", StringComparison.OrdinalIgnoreCase)
                .Replace("Ethernet", "Et", StringComparison.OrdinalIgnoreCase)
                .Replace("Management", "Mgmt", StringComparison.OrdinalIgnoreCase)
                .Replace("Serial", "Se", StringComparison.OrdinalIgnoreCase)
                .Replace("Loopback", "Lo", StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasTokenPrefix(string text, string prefix)
        {
            foreach (string token in text.Split(new[] { ' ', '-', '_', '.', '/', '\\', ':', '(', ')' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (token.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                    (token.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && token.Length > prefix.Length && char.IsDigit(token[prefix.Length])))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
