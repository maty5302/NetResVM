namespace BusinessLayer.DTOs
{
    /// <summary>
    /// Reprezentuje vizuální topologii laboratoře (uzly, spoje a připravený SVG viewBox) spočítanou na backendu v C#.
    /// </summary>
    public class LabTopologyDTO
    {
        /// <summary>
        /// Seznam uzlů na plátně topologie.
        /// </summary>
        public List<TopologyNodeDTO> Nodes { get; set; } = new List<TopologyNodeDTO>();

        /// <summary>
        /// Seznam síťových spojů mezi uzly.
        /// </summary>
        public List<TopologyLinkDTO> Links { get; set; } = new List<TopologyLinkDTO>();

        /// <summary>
        /// Hodnota atributu viewBox pro SVG element ("minX minY width height"), předpočítaná v C#.
        /// </summary>
        public string ViewBox { get; set; } = "0 0 800 500";
    }

    /// <summary>
    /// Reprezentuje jeden uzel v topologii včetně souřadnic a vizuálních vlastností spočítaných v C#.
    /// </summary>
    public class TopologyNodeDTO
    {
        public string Id { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string NodeDefinition { get; set; } = string.Empty;
        public string State { get; set; } = string.Empty;

        public int X { get; set; }
        public int Y { get; set; }

        /// <summary>
        /// Kategorie zařízení ("router", "switch", "firewall", "cloud", "network", "host") určená v C# podle typu uzlu.
        /// </summary>
        public string Category { get; set; } = "router";

        /// <summary>
        /// Barva ikony uzlu podle typu zařízení.
        /// </summary>
        public string Color { get; set; } = "#0369a1";

        /// <summary>
        /// Barva indikátoru stavu (zelená pro běžící, červená pro zastavený, prázdný řetězec pro pasivní síťové objekty).
        /// </summary>
        public string StatusColor { get; set; } = "#ef4444";
    }

    /// <summary>
    /// Reprezentuje spoj (kabel) mezi dvěma uzly se souřadnicemi předpočítanými v C#.
    /// </summary>
    public class TopologyLinkDTO
    {
        public string Id { get; set; } = string.Empty;
        public string SourceNodeId { get; set; } = string.Empty;
        public string TargetNodeId { get; set; } = string.Empty;
        public string SourceInterfaceLabel { get; set; } = string.Empty;
        public string TargetInterfaceLabel { get; set; } = string.Empty;

        public int X1 { get; set; }
        public int Y1 { get; set; }
        public int X2 { get; set; }
        public int Y2 { get; set; }

        /// <summary>
        /// Souřadnice popisku zdrojového rozhraní (cca ve čtvrtině délky linky).
        /// </summary>
        public int SourceLabelX { get; set; }
        public int SourceLabelY { get; set; }

        /// <summary>
        /// Souřadnice popisku cílového rozhraní (cca ve třech čtvrtinách délky linky).
        /// </summary>
        public int TargetLabelX { get; set; }
        public int TargetLabelY { get; set; }
    }

    /// <summary>
    /// Platformově nezávislý vstupní popis jednoho uzlu (zařízení, cloudu nebo sítě) pro <see cref="Services.LabTopologyBuilder"/>.
    /// Slouží jako jednotný vstup pro všechny současné i budoucí adaptéry virtualizačních platforem (CML, EVE-NG, PNETLab, GNS3, ...).
    /// </summary>
    public class TopologyNodeInput
    {
        public string Id { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;

        /// <summary>
        /// Název definice/šablony zařízení zobrazovaný pod popiskem uzlu (např. "iosv", "vios", "pnet0").
        /// </summary>
        public string NodeDefinition { get; set; } = string.Empty;

        /// <summary>
        /// Volitelná doplňující nápověda pro klasifikaci typu zařízení (např. název ikony nebo image z EVE-NG/PNETLab).
        /// </summary>
        public string? TypeHint { get; set; }

        /// <summary>
        /// Volitelné přímé vynucení kategorie ("router", "switch", "firewall", "cloud", "network", "host").
        /// Pokud je prázdné, určí se automaticky z <see cref="NodeDefinition"/> a <see cref="TypeHint"/>.
        /// </summary>
        public string? CategoryOverride { get; set; }

        /// <summary>
        /// Stav uzlu (např. "STARTED", "RUNNING", "BOOTED", "STOPPED" nebo "NETWORK" pro pasivní síťové prvky).
        /// </summary>
        public string State { get; set; } = "STOPPED";

        public double X { get; set; }
        public double Y { get; set; }
    }

    /// <summary>
    /// Platformově nezávislý vstupní popis jednoho spoje mezi dvěma uzly pro <see cref="Services.LabTopologyBuilder"/>.
    /// </summary>
    public class TopologyLinkInput
    {
        public string Id { get; set; } = string.Empty;
        public string SourceNodeId { get; set; } = string.Empty;
        public string TargetNodeId { get; set; } = string.Empty;
        public string? SourceInterfaceLabel { get; set; }
        public string? TargetInterfaceLabel { get; set; }
    }
}
