--[[
name: plan-propose
description: "Proposes a plan for the user to approve. Use it in plan mode when the plan is ready - the user sees the summary and the steps, then approves the plan or rejects it with a comment. On approval plan mode turns off and the steps become the todo list."
argument-schema: |
  {
    "type": "object",
    "properties": {
      "summary": {
        "type": "string",
        "description": "A short summary of the plan: what it changes and why."
      },
      "steps": {
        "type": "array",
        "items": {"type": "string"},
        "description": "The ordered concrete steps of the plan, one per item."
      }
    },
    "required": ["steps"],
    "additionalProperties": false
  }
behaviours:
  - user-interaction
icon: Planner
]]

local call = dass.tool.current_call()

local function fail(message)
	if call then
		call:complete(false)
	end
	print(message)
end

if call == nil then
	error("plan-propose must run as a tool call")
end

if todoplan == nil then
	fail("The todo-plan Lua script is not loaded, so the plan cannot be proposed.")
	return
end

local steps = {}
for _, step in ipairs(tool_args.steps or {}) do
	local text = tostring(step or ""):match("^%s*(.-)%s*$")
	if text ~= "" then
		steps[#steps + 1] = text
	end
end

if #steps == 0 then
	fail("plan-propose requires at least one non-empty step in `steps`.")
	return
end

local summary = tostring(tool_args.summary or ""):match("^%s*(.-)%s*$")

local step_vms = {}
for index, text in ipairs(steps) do
	step_vms[index] = { number = tostring(index) .. ".", text = text }
end

local resolved = false
local completion = task.create()
local function resolve(value)
	if resolved then
		return
	end
	resolved = true
	completion:set_result(value)
end

local vm = {
	summary = summary,
	hasSummary = summary ~= "",
	steps = step_vms,
	comment = "",
	commentPlaceholder = dass.locale.get({
		"Comment for a rejection (optional)",
		["ru-RU"] = "Комментарий к отказу (необязательно)",
	}),
	approveLabel = dass.locale.get({ "Approve", ["ru-RU"] = "Одобрить" }),
	rejectLabel = dass.locale.get({ "Reject", ["ru-RU"] = "Отклонить" }),
	approve = function()
		resolve({ approved = true })
	end,
	reject = function(self)
		resolve({ approved = false, comment = tostring(self and self.comment or "") })
	end,
}

local AXAML = [==[
<StackPanel xmlns="https://github.com/avaloniaui" Spacing="6" Margin="10">
	<TextBlock Text="{Binding summary}" TextWrapping="Wrap" IsVisible="{Binding hasSummary}" />
	<ItemsControl ItemsSource="{Binding steps}">
		<ItemsControl.ItemTemplate>
			<DataTemplate>
				<Grid ColumnDefinitions="Auto,*" Margin="0,2,0,2">
					<TextBlock Grid.Column="0" Text="{Binding number}" FontWeight="SemiBold" Margin="0,0,6,0" />
					<TextBlock Grid.Column="1" Text="{Binding text}" TextWrapping="Wrap" />
				</Grid>
			</DataTemplate>
		</ItemsControl.ItemTemplate>
	</ItemsControl>
	<TextBox Text="{Binding comment, Mode=TwoWay}" Watermark="{Binding commentPlaceholder}" />
	<StackPanel Orientation="Horizontal" Spacing="6">
		<Button Classes="accent" Command="{Binding approve}" Content="{Binding approveLabel}" />
		<Button Command="{Binding reject}" Content="{Binding rejectLabel}" />
	</StackPanel>
</StackPanel>
]==]

local ui = dass.ui.create_control(AXAML, vm)
call:append_data(ui)

time.set_timeout(600000, function()
	resolve(nil)
end)

local answer = await completion

if answer == nil then
	fail("The user did not answer in time and the plan was not approved. Ask the user what to do next.")
	return
end

if answer.approved then
	todoplan.replace_with_steps(steps)
	todoplan.set_plan_mode(false)
	print("The user approved the plan. Plan mode is off and the steps became the todo list:")
	print(todoplan.list_text())
else
	local comment = tostring(answer.comment or ""):match("^%s*(.-)%s*$")
	if comment ~= "" then
		print("The user rejected the plan with the comment: " .. comment)
	else
		print("The user rejected the plan without a comment.")
	end
	print("Revise the plan and call plan-propose again, or ask the user what to change.")
end
