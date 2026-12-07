using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KRAB.Graph
{
	/// <summary>
	/// Composite edit operations for the editor UI, built on the KrabGraph primitives.
	/// They keep the invariants validation relies on: contiguous ports on dynamic
	/// operators, weights list in step with ports. Callers wrap each one in Mutate().
	/// </summary>
	public static class KrabGraphEdits
	{
		public static int CountInputPorts(KrabGraph graph, KrabNode node)
		{
			if (node.IsKnown && !node.Info.HasDynamicInputs)
			{
				return node.Info.fixedInputs;
			}
			int count = 0;
			foreach (KrabLink link in graph.Links)
			{
				if (link.toId == node.id && link.toPort + 1 > count)
				{
					count = link.toPort + 1;
				}
			}
			foreach (KrabPortDefault def in graph.Defaults)
			{
				if (def.nodeId == node.id && def.port + 1 > count)
				{
					count = def.port + 1;
				}
			}
			return count;
		}

		/// <summary>
		/// A frozen port is one past a fixed-arity node's inputs that still carries a link
		/// or DEFAULT, left over from an operator change (WeightedSum of 3 -> Min). The
		/// evaluator ignores it; it comes back to life if the node changes to an operator
		/// whose arity covers it again.
		/// </summary>
		public static bool IsFrozenPort(KrabNode node, int port)
		{
			return node.IsKnown && !node.Info.HasDynamicInputs && port >= node.Info.fixedInputs;
		}

		/// <summary>
		/// Ports the tree draws: the active ones plus any frozen port still wired. Equal
		/// to CountInputPorts except on a fixed-arity node holding frozen terms.
		/// </summary>
		public static int CountDrawnPorts(KrabGraph graph, KrabNode node)
		{
			int count = CountInputPorts(graph, node);
			if (!node.IsKnown || node.Info.HasDynamicInputs)
			{
				return count;
			}
			foreach (KrabLink link in graph.Links)
			{
				if (link.toId == node.id && link.toPort + 1 > count)
				{
					count = link.toPort + 1;
				}
			}
			foreach (KrabPortDefault def in graph.Defaults)
			{
				if (def.nodeId == node.id && def.port + 1 > count)
				{
					count = def.port + 1;
				}
			}
			return count;
		}

		/// <summary>
		/// Change an operator in place: same id, links, DEFAULTs, weights and params (the
		/// round-trip policy of SetSubtype). Terms past a fixed arity freeze rather than
		/// being dropped; required ports still empty get placeholder Constants.
		/// </summary>
		public static bool ChangeOperator(KrabGraph graph, KrabNode node, string subtype)
		{
			if (node.subtypeName == subtype)
			{
				return false;
			}
			node.SetSubtype(subtype);
			FillRequiredPorts(graph, node);
			return true;
		}

		/// <summary>Append a term to a dynamic group as a placeholder Constant, which the source picker then replaces.</summary>
		public static KrabNode AddTerm(KrabGraph graph, KrabNode group)
		{
			return AddPlaceholder(graph, group, CountInputPorts(graph, group));
		}

		/// <summary>Wire a placeholder Constant into a port, valued at the port's neutral
		/// input (0, or 1 where 0 would cancel the node: Product, And, a divisor...).</summary>
		private static KrabNode AddPlaceholder(KrabGraph graph, KrabNode node, int port)
		{
			KrabNode source = KrabNode.Create(graph.NewNodeId(), "Constant");
			source.SetParam("value", node.Info != null ? node.Info.PlaceholderValue(port) : 0f);
			graph.AddNode(source);
			graph.AddLink(source.id, node.id, port);
			return source;
		}

		/// <summary>
		/// Add a nested sub-group term of the given subtype (the "visual parentheses"),
		/// auto-filling however many ports it needs (MinInputs if dynamic, else the fixed
		/// arity) with placeholder Constants so it validates immediately.
		/// </summary>
		public static KrabNode AddSubgroup(KrabGraph graph, KrabNode group, string subtype = "WeightedSum")
		{
			int port = CountInputPorts(graph, group);
			KrabNode sub = KrabNode.Create(graph.NewNodeId(), subtype);
			graph.AddNode(sub);
			graph.AddLink(sub.id, group.id, port);
			FillRequiredPorts(graph, sub);
			return sub;
		}

		/// <summary>
		/// Fills a node's empty required ports with placeholder Constants, by explicit
		/// index rather than AddTerm: CountInputPorts on a fixed-arity node always returns
		/// its fixed arity, so it cannot mean "the next empty slot". On a dynamic node the
		/// range also covers gaps below its highest wired port (validation wants them
		/// contiguous). Ports already holding a link or a DEFAULT are left alone.
		/// </summary>
		private static void FillRequiredPorts(KrabGraph graph, KrabNode node)
		{
			SubtypeInfo info = node.Info;
			int neededPorts = info == null ? 1
				: info.HasDynamicInputs ? System.Math.Max(info.MinInputs, CountInputPorts(graph, node))
				: info.fixedInputs;
			for (int p = 0; p < neededPorts; p++)
			{
				if (graph.FindLinkTo(node.id, p) != null || graph.FindDefault(node.id, p) != null)
				{
					continue;
				}
				AddPlaceholder(graph, node, p);
			}
		}

		/// <summary>
		/// Remove the term at a port of a dynamic group, or a frozen term of a fixed one:
		/// unlink, prune the upstream subtree when it feeds nothing else, close the port
		/// gap (validation requires contiguity) and compact the weights list accordingly.
		/// </summary>
		public static void RemoveTerm(KrabGraph graph, KrabNode group, int port)
		{
			KrabLink link = graph.FindLinkTo(group.id, port);
			if (link != null)
			{
				graph.Links.Remove(link);
				KrabNode upstream = graph.FindNode(link.fromId);
				if (upstream != null)
				{
					PruneIfOrphan(graph, upstream);
				}
			}
			KrabPortDefault def = graph.FindDefault(group.id, port);
			if (def != null)
			{
				graph.Defaults.Remove(def);
			}
			foreach (KrabLink other in graph.Links)
			{
				if (other.toId == group.id && other.toPort > port)
				{
					other.toPort--;
				}
			}
			foreach (KrabPortDefault other in graph.Defaults)
			{
				if (other.nodeId == group.id && other.port > port)
				{
					other.port--;
				}
			}
			CompactWeights(group, port);
		}

		/// <summary>
		/// Remove the term at a fixed-arity port (an output's root, a Remap's input...):
		/// unlink and prune like RemoveTerm, but the port cannot close, so it falls back
		/// to an explicit DEFAULT 0 to keep validation from flagging it unconnected.
		/// </summary>
		public static void ClearTerm(KrabGraph graph, KrabNode target, int port)
		{
			ClearPort(graph, target, port);
			graph.SetDefault(target.id, port, 0f);
		}

		/// <summary>Recursively remove a node (and its exclusive feeders) once nothing consumes it.</summary>
		private static void PruneIfOrphan(KrabGraph graph, KrabNode node)
		{
			foreach (KrabLink link in graph.Links)
			{
				if (link.fromId == node.id)
				{
					return; // still feeds something
				}
			}
			List<KrabNode> feeders = new List<KrabNode>();
			foreach (KrabLink link in graph.Links)
			{
				if (link.toId == node.id)
				{
					KrabNode feeder = graph.FindNode(link.fromId);
					if (feeder != null)
					{
						feeders.Add(feeder);
					}
				}
			}
			graph.RemoveNode(node);
			foreach (KrabNode feeder in feeders)
			{
				PruneIfOrphan(graph, feeder);
			}
		}

		private static void CompactWeights(KrabNode group, int removedPort)
		{
			if (!group.HasParam("weights"))
			{
				return;
			}
			float[] weights = group.GetFloats("weights");
			if (removedPort >= weights.Length)
			{
				return;
			}
			StringBuilder builder = new StringBuilder();
			for (int i = 0; i < weights.Length; i++)
			{
				if (i == removedPort)
				{
					continue;
				}
				builder.Append(builder.Length > 0 ? ", " : "")
					.Append(weights[i].ToString(CultureInfo.InvariantCulture));
			}
			group.SetParam("weights", builder.ToString());
		}

		/// <summary>New output node; port 0 gets an explicit DEFAULT so the graph stays valid.</summary>
		public static KrabNode AddOutput(KrabGraph graph, bool axis)
		{
			KrabNode output = KrabNode.Create(graph.NewNodeId(), axis ? "AxisOutput" : "ActionTrigger");
			if (!axis)
			{
				output.SetParam("edge", "rising");
			}
			graph.AddNode(output);
			graph.SetDefault(output.id, 0, 0f);
			return output;
		}

		/// <summary>
		/// Start a tree on an empty input port (e.g. a fresh output): replaces the
		/// port DEFAULT with a new WeightedSum group holding one placeholder term.
		/// </summary>
		public static KrabNode ConnectNewGroup(KrabGraph graph, KrabNode target, int port)
		{
			KrabPortDefault def = graph.FindDefault(target.id, port);
			if (def != null)
			{
				graph.Defaults.Remove(def);
			}
			KrabNode group = KrabNode.Create(graph.NewNodeId(), "WeightedSum");
			graph.AddNode(group);
			graph.AddLink(group.id, target.id, port);
			AddTerm(graph, group);
			return group;
		}

		/// <summary>Remove an output node; the feeding subtree is pruned when exclusive.</summary>
		public static void RemoveOutput(KrabGraph graph, KrabNode output)
		{
			KrabLink link = graph.FindLinkTo(output.id, 0);
			KrabNode upstream = link != null ? graph.FindNode(link.fromId) : null;
			graph.RemoveNode(output);
			if (upstream != null)
			{
				PruneIfOrphan(graph, upstream);
			}
		}

		// ---- source picker support ----

		/// <summary>Unlink whatever feeds this port (pruning an exclusive subtree) without moving other ports.</summary>
		private static void ClearPort(KrabGraph graph, KrabNode target, int port)
		{
			KrabLink link = graph.FindLinkTo(target.id, port);
			if (link != null)
			{
				graph.Links.Remove(link);
				KrabNode upstream = graph.FindNode(link.fromId);
				if (upstream != null)
				{
					PruneIfOrphan(graph, upstream);
				}
			}
			KrabPortDefault def = graph.FindDefault(target.id, port);
			if (def != null)
			{
				graph.Defaults.Remove(def);
			}
		}

		/// <summary>Replace the source feeding a port with a fresh node of the given subtype.</summary>
		public static KrabNode ReplaceTermWithSource(KrabGraph graph, KrabNode target, int port, string subtype)
		{
			ClearPort(graph, target, port);
			KrabNode source = KrabNode.Create(graph.NewNodeId(), subtype);
			graph.AddNode(source);
			graph.AddLink(source.id, target.id, port);
			return source;
		}

		/// <summary>
		/// Replace whatever feeds a port with a fresh operator, auto-filling its required
		/// ports. Works on any port, a fixed-arity node's included, and on the first free
		/// port of a dynamic group (ClearPort is then a no-op), which is how "+ Term" appends.
		/// </summary>
		public static KrabNode ReplaceTermWithOperator(KrabGraph graph, KrabNode target, int port, string subtype)
		{
			ClearPort(graph, target, port);
			KrabNode node = KrabNode.Create(graph.NewNodeId(), subtype);
			graph.AddNode(node);
			graph.AddLink(node.id, target.id, port);
			FillRequiredPorts(graph, node);
			return node;
		}

		/// <summary>
		/// Feed a port from an already-existing node (signal reuse — the fan-out the
		/// tree view cannot draw twice). Refused when it would create a cycle, i.e.
		/// when the chosen node is downstream of the target.
		/// </summary>
		public static bool ReplaceTermWithExisting(KrabGraph graph, KrabNode target, int port, KrabNode existing)
		{
			if (existing == target || IsDownstream(graph, target, existing))
			{
				return false;
			}
			// Link first, prune after: the reused node may sit inside the subtree being
			// replaced (an operator swapped for one of its own inputs), and pruning that
			// subtree first would delete it.
			KrabLink old = graph.FindLinkTo(target.id, port);
			if (old != null)
			{
				graph.Links.Remove(old);
			}
			KrabPortDefault def = graph.FindDefault(target.id, port);
			if (def != null)
			{
				graph.Defaults.Remove(def);
			}
			graph.AddLink(existing.id, target.id, port).reuse = true;
			KrabNode oldUpstream = old != null ? graph.FindNode(old.fromId) : null;
			if (oldUpstream != null)
			{
				PruneIfOrphan(graph, oldUpstream);
			}
			// The pruned subtree may have held the reused node's home link.
			NormalizeReuse(graph);
			return true;
		}

		// ---- signal reuse: one "home" link per node, every other consumer a reference ----

		/// <summary>
		/// Leaves every node that feeds something with exactly one home link (reuse =
		/// false) and marks the rest as reuse. An existing live home is kept; a home that
		/// only reaches a frozen port hands over to a live reference, so the node stays
		/// editable; a node left with references only (its home removed) gets the first
		/// one promoted. Older graphs, where every link loads as home, keep the first.
		/// Returns the number of flags changed.
		/// </summary>
		public static int NormalizeReuse(KrabGraph graph)
		{
			Dictionary<string, List<KrabLink>> byFrom = new Dictionary<string, List<KrabLink>>();
			foreach (KrabLink link in graph.Links)
			{
				if (string.IsNullOrEmpty(link.fromId))
				{
					continue;
				}
				if (!byFrom.TryGetValue(link.fromId, out List<KrabLink> list))
				{
					list = new List<KrabLink>();
					byFrom.Add(link.fromId, list);
				}
				list.Add(link);
			}
			int changed = 0;
			foreach (List<KrabLink> links in byFrom.Values)
			{
				KrabLink home = PickHome(graph, links);
				foreach (KrabLink link in links)
				{
					bool reuse = link != home;
					if (link.reuse != reuse)
					{
						link.reuse = reuse;
						changed++;
					}
				}
			}
			return changed;
		}

		private static KrabLink PickHome(KrabGraph graph, List<KrabLink> links)
		{
			KrabLink firstLive = null;
			KrabLink firstHome = null;
			foreach (KrabLink link in links)
			{
				bool live = IsLiveLink(graph, link);
				if (!link.reuse && live)
				{
					return link;
				}
				if (live && firstLive == null)
				{
					firstLive = link;
				}
				if (!link.reuse && firstHome == null)
				{
					firstHome = link;
				}
			}
			return firstLive ?? firstHome ?? links[0];
		}

		private static bool IsLiveLink(KrabGraph graph, KrabLink link)
		{
			KrabNode to = graph.FindNode(link.toId);
			return to != null && !IsFrozenPort(to, link.toPort);
		}

		/// <summary>The link under which the tree draws this node expanded, or null when it feeds nothing.</summary>
		public static KrabLink HomeLink(KrabGraph graph, KrabNode node)
		{
			foreach (KrabLink link in graph.Links)
			{
				if (link.fromId == node.id && !link.reuse)
				{
					return link;
				}
			}
			return null;
		}

		/// <summary>
		/// The output a node's home chain ends at (home link to its consumer, that
		/// consumer's home link, ...), or null when the chain stops short of one.
		/// </summary>
		public static KrabNode HomeOutput(KrabGraph graph, KrabNode node)
		{
			KrabNode current = node;
			for (int guard = 0; guard < graph.Nodes.Count && current != null; guard++)
			{
				if (current.IsKnown && current.Info.kind == NodeKind.Output)
				{
					return current;
				}
				KrabLink home = HomeLink(graph, current);
				current = home != null ? graph.FindNode(home.toId) : null;
			}
			return null;
		}

		/// <summary>True when <paramref name="node"/> is reachable following links out of <paramref name="from"/>.</summary>
		public static bool IsDownstream(KrabGraph graph, KrabNode from, KrabNode node)
		{
			List<KrabNode> frontier = new List<KrabNode> { from };
			HashSet<KrabNode> seen = new HashSet<KrabNode> { from };
			while (frontier.Count > 0)
			{
				KrabNode current = frontier[frontier.Count - 1];
				frontier.RemoveAt(frontier.Count - 1);
				foreach (KrabLink link in graph.Links)
				{
					if (link.fromId != current.id)
					{
						continue;
					}
					KrabNode next = graph.FindNode(link.toId);
					if (next == node)
					{
						return true;
					}
					if (next != null && seen.Add(next))
					{
						frontier.Add(next);
					}
				}
			}
			return false;
		}

		/// <summary>
		/// Nodes offerable as reused signals for a port of <paramref name="target"/>:
		/// sources and operators (not outputs), excluding the target itself, anything
		/// downstream of it (cycle), and whatever already feeds that port.
		/// </summary>
		public static List<KrabNode> ReusableSignals(KrabGraph graph, KrabNode target, int port)
		{
			KrabLink existing = graph.FindLinkTo(target.id, port);
			List<KrabNode> result = new List<KrabNode>();
			foreach (KrabNode node in graph.Nodes)
			{
				if (!node.IsKnown || node.Info.kind == NodeKind.Output || node == target)
				{
					continue;
				}
				if (existing != null && existing.fromId == node.id)
				{
					continue;
				}
				if (IsDownstream(graph, target, node))
				{
					continue;
				}
				result.Add(node);
			}
			return result;
		}

		// ---- copy/paste of a whole input/operator subtree across outputs ----

		private const string ClipboardNodeName = "KRAB_CLIPBOARD";
		private const string ClipboardRootKey = "rootId";

		/// <summary>All nodes reachable by following link wiring upstream from root
		/// (root included) — the whole tree of inputs/operators that feeds it.</summary>
		private static List<KrabNode> CollectUpstream(KrabGraph graph, KrabNode root)
		{
			List<KrabNode> result = new List<KrabNode>();
			HashSet<KrabNode> seen = new HashSet<KrabNode> { root };
			List<KrabNode> stack = new List<KrabNode> { root };
			while (stack.Count > 0)
			{
				KrabNode current = stack[stack.Count - 1];
				stack.RemoveAt(stack.Count - 1);
				result.Add(current);
				foreach (KrabLink link in graph.Links)
				{
					if (link.toId != current.id)
					{
						continue;
					}
					KrabNode from = graph.FindNode(link.fromId);
					if (from != null && seen.Add(from))
					{
						stack.Add(from);
					}
				}
			}
			return result;
		}

		/// <summary>
		/// Serializes the whole input/operator subtree feeding a port into a portable string,
		/// so a combination can be replicated on another output. The clipboard text keeps the
		/// original ids; PasteSubtree mints fresh ones. Null when the port has nothing wired.
		/// </summary>
		public static string CopySubtree(KrabGraph graph, KrabNode target, int port)
		{
			KrabLink rootLink = graph.FindLinkTo(target.id, port);
			KrabNode root = rootLink != null ? graph.FindNode(rootLink.fromId) : null;
			if (root == null)
			{
				return null;
			}
			List<KrabNode> subtree = CollectUpstream(graph, root);
			HashSet<string> ids = new HashSet<string>();
			foreach (KrabNode n in subtree)
			{
				ids.Add(n.id);
			}
			ConfigNode clip = new ConfigNode(ClipboardNodeName);
			clip.AddValue(ClipboardRootKey, root.id);
			foreach (KrabNode n in subtree)
			{
				clip.AddNode(n.Save());
			}
			foreach (KrabLink link in graph.Links)
			{
				if (ids.Contains(link.fromId) && ids.Contains(link.toId))
				{
					clip.AddNode(link.Save());
				}
			}
			foreach (KrabPortDefault def in graph.Defaults)
			{
				if (ids.Contains(def.nodeId))
				{
					clip.AddNode(def.Save());
				}
			}
			return clip.ToString();
		}

		/// <summary>
		/// Clones a subtree copied by CopySubtree with fresh ids throughout, so every paste
		/// yields an independent copy, then wires the clone into the port, replacing whatever
		/// fed it before. False when the clipboard is empty or unparseable.
		/// </summary>
		public static bool PasteSubtree(KrabGraph graph, KrabNode target, int port, string clipboardText)
		{
			if (string.IsNullOrEmpty(clipboardText))
			{
				return false;
			}
			ConfigNode clip = ConfigNode.Parse(clipboardText)?.GetNode(ClipboardNodeName);
			string rootId = clip?.GetValue(ClipboardRootKey);
			if (string.IsNullOrEmpty(rootId))
			{
				return false;
			}

			Dictionary<string, string> idMap = new Dictionary<string, string>();
			List<KrabNode> cloned = new List<KrabNode>();
			foreach (ConfigNode nodeCfg in clip.GetNodes("NODE"))
			{
				KrabNode source = KrabNode.Load(nodeCfg);
				string newId = graph.NewNodeId();
				idMap[source.id] = newId;
				source.id = newId;
				cloned.Add(source);
			}
			foreach (KrabNode n in cloned)
			{
				graph.AddNode(n);
			}
			foreach (ConfigNode linkCfg in clip.GetNodes("LINK"))
			{
				KrabLink link = KrabLink.Load(linkCfg);
				if (idMap.TryGetValue(link.fromId, out string newFrom) && idMap.TryGetValue(link.toId, out string newTo))
				{
					graph.AddLink(newFrom, newTo, link.toPort);
				}
			}
			foreach (ConfigNode defCfg in clip.GetNodes("DEFAULT"))
			{
				KrabPortDefault def = KrabPortDefault.Load(defCfg);
				if (idMap.TryGetValue(def.nodeId, out string newNodeId))
				{
					graph.SetDefault(newNodeId, def.port, def.value);
				}
			}
			if (!idMap.TryGetValue(rootId, out string newRootId))
			{
				return false;
			}
			ClearPort(graph, target, port);
			graph.AddLink(newRootId, target.id, port);
			NormalizeReuse(graph);
			return true;
		}
	}
}
