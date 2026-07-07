# External Tool Module

The ExternalTool module allows users to create and execute custom tools written in **Node.js** or **Python** scripts. This extends the agent's capabilities beyond built-in tools by enabling arbitrary script execution.

## Overview

The module is exposed as a named `ToolCollection` called **`[ExternalTool]`**. It contains:

| Tool Name | Description |
|-----------|-------------|
| `create_external_tool` | Registers a new reusable tool from a Node.js or Python script |
| `run_external_tool` | Executes a one-off script without permanent registration |

## Creating a Reusable Tool

Use `[ExternalTool] create_external_tool` to define a new tool. Once created, the tool can be called directly by its name (prefixed with `[ExternalTool]`).

### Parameters

- **toolName** (required): Unique name for the tool (no brackets allowed).
- **description** (required): What the tool does — helps the LLM decide when to call it.
- **runtime** (optional): `"node"` (default) or `"py"`.
- **scriptPath** (optional): Path to an existing script file.
- **scriptContent** (optional): Inline script content (used when `useInlineScript` is true).
- **useInlineScript** (optional): Set to `true` to treat `scriptContent` as the full script.

### Example

```json
{
  "toolName": "greet_user",
  "description": "Generates a personalized greeting message",
  "runtime": "node",
  "useInlineScript": true,
  "scriptContent": "const input = JSON.parse(require('fs').readFileSync(0, 'utf-8')); console.log(JSON.stringify({ content: `Hello, ${input.name}!` }));"
}
```

After creation, the tool is available as **`[ExternalTool] greet_user`**.

## Running a One-Off Script

Use `[ExternalTool] run_external_tool` to execute a script without registering it permanently.

### Parameters

- **runtime** (required): `"node"` or `"py"`.
- **scriptPath** or **scriptContent**: The script source.
- **useInlineScript**: Whether `scriptContent` is inline.
- **input** (optional): JSON-serialized data passed to the script via stdin.
- **timeoutSeconds** (optional): Execution timeout (default: 30).

## Script Protocol

All external tools follow a simple stdin/stdout protocol:

1. **Input**: The script receives JSON data on **stdin**.
2. **Output**: The script writes its result as JSON to **stdout**, with at minimum a `"content"` field.
3. **Errors**: Error information should be written to **stderr**.
4. **Exit Code**: Exit code `0` indicates success; any other code indicates failure.

### Node.js Template

```javascript
// Read input from stdin
const input = JSON.parse(require('fs').readFileSync(0, 'utf-8'));

// Your logic here
const result = { content: `Processed: ${JSON.stringify(input)}` };

// Output result as JSON
console.log(JSON.stringify(result));
```

### Python Template

```python
import sys, json

# Read input from stdin
input_data = json.loads(sys.stdin.read())

# Your logic here
result = {"content": f"Processed: {json.dumps(input_data)}"}

# Output result as JSON
print(json.dumps(result))
```

## Security Notes

- Scripts run with the same privileges as the agent process.
- Temporary files created for inline scripts are deleted after execution.
- Timeouts prevent runaway scripts from blocking the agent.
- Use with trusted scripts only.
