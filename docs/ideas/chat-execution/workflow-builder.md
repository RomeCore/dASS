# Chat workflow graph replacing execution stages

Status: open
Type: task
Blocked by:

## Requested

- Replace the multi-agent execution stages with a visual workflow builder: a node graph describing the chat's state
  machine, so the logic currently spread across execution stages, message visibility settings and automatic memory
  settings collapses into one place.
- A node is an execution step of the chat, not a dataflow terminal - the graph is not required to converge on a single
  output.
- Ports carry two kinds of things: triggers (an activation with a typed payload, like `Task<T>`) and plain data
  (`T`). Wiring a trigger output into a trigger input drops the payload to a bare activation; the data must be wired
  explicitly.
- Nodes differ by activation: push nodes fire when an upstream node triggers them, pull nodes are evaluated on demand
  by the node that consumes them (a web search node runs only when its consumer activates).
- A start node fires on a generation request and emits the start trigger.
- A chat-agent execution node takes a trigger and the chat's context (message history with the system prompt,
  accepting text, domain messages and rendered block messages), and emits the generated messages as a trigger. Wiring
  its output into another agent node's trigger clamps the payload away; the context is supplied explicitly.
- The executing node's position must be stamped on generated messages so a run can resume after interruption, next to
  the agent id that already lives on messages.
- An LLM transformer node converts its input data into a declared output shape by a prompt, with named and
  configurable inputs and outputs.
- A conditional node takes a trigger and data and routes the trigger to one of two outputs (true/false) by an
  expression.
- A Lua script node runs a script on trigger or by pull.
- A sub-agent node runs a predefined sub-agent addon or a fully ad-hoc one.
- The chat-agent execution node should not accept a context port but an already-configured chat agent: manually
  adding or modifying context messages would cause deviations in SCM state, in what other agents may read, and so on.
- Chat agents must be abstracted behind a descriptor interface that exposes ready-to-use addon sets (tools, skills,
  sub-agents, prompt parts, memory blocks, and the rest) as properties, with two implementations: one resolving the
  sets from the chat agent configuration and the chat settings service, and one manual with hand-set addons.
- A separate chat-agent node builds an ad-hoc agent with a dynamic addon set or augments an existing chat agent (for
  example, to add context).
- When no chat agent is wired into the execution node, the node selects one of the configured chat agents.

## Proposed design

- **The graph is a state machine over the turn loop, not a dataflow pipeline.** The existing turn loop already keeps
  its cursor on the last assistant message - its agent id plus the stage id - and resumes from there; the workflow
  node id takes the place of the stage id and no new persisted cursor is needed. An unknown or removed node restarts
  the run at the start node, matching how a message whose stage is gone behaves today.
- **A stage is not an agent.** The current stage types (sequential, round-robin, random, router-based adaptive,
  mention-only) are selection policies over a set of agents. In a graph each becomes a selector node with one output
  per chosen branch, with a loop-back edge for the repeatable ones; a plain chain of agent nodes is the sequential
  case.
- **An agent's prompt is not a message list.** It is composed from the effective messages (visibility filters,
  checkpoints, round window), the anchored section header, live-tail contexts, supersede stamps and notifications.
  Therefore "add context" to an agent is adding a prompt context (live-tail or supersede) or an extra prompt section
  to its prompt context set, never a mutation of the chat history.
- **A sub-agent node is not an agent node.** Sub-agent calls run as agentic tasks: they do not write chat messages,
  they return a value, and they resolve their own tools, skills and model. Their output is data, not a chat change.
- **The descriptor is the ready-to-use agent, not a view over settings.** It exposes the resolved addon sets and
  effective scalar settings as properties computed on access (so profile changes are seen immediately); it exposes no
  configuration objects. Resolving configuration into sets stays inside the configuration-backed implementation; the
  manual implementation builds sets directly from the addon catalogue and needs neither the chat settings service
  nor the collectors.
- **A manual agent's identity is the graph node.** Its id must be the node id and stay stable across turns: the
  message sender id, visibility comparisons and prompt anchors all key on it, and a sender descriptor that cannot be
  resolved is currently treated as "deleted agent" (its share filters skip, everything becomes visible). A descriptor
  resolver covering both configured and workflow-owned agents is therefore a prerequisite.
- **Mutable agent state needs a home for manual agents.** Per-agent runtime state such as a frozen static prompt
  snapshot belongs to the node configuration for a manual agent, or the static prompt mode is unavailable to it.
- **Values that must outlive one run live on messages as additional data**, as checkpoints and SCM stamps already
  do; pull results are memoised only within one run.
- **Push branches run sequentially at first.** The chat history is append-only and message order matters; parallel
  push branches are deferred until a barrier node is designed around that.

## Alternatives considered

- **A context port on the chat-agent execution node.** Refused: passing messages in bypasses visibility, SCM
  composition and branch semantics, and any manual edit of the history deviates from what the prompt composer
  expects. The agent descriptor port replaces it.
- **Methods on the descriptor taking the chat settings as a parameter.** Refused: the descriptor is constructed from
  the agent configuration and the chat settings service, so it can answer with effective values directly.

## Not in scope

- Parallel execution of push branches, and a join/barrier node.
- Script engines other than Lua for the script node.
- The visual editor itself (canvas, layout, rendering) and WebUI parity.
- Migrating existing execution stages and settings UI.

## Comments
