"""Run exported Engine requests using the configured Light route; never execute plans/tools."""
import json
import pathlib
import sys
import urllib.request

source, output = map(pathlib.Path, sys.argv[1:3])
config = json.loads(pathlib.Path('/var/lib/aurora-gateway/provider.json').read_text())
route = config['light']
connection = next(c for c in config['connections'] if c['id'] == route['connection_id'])
results = []
for path in sorted(source.glob('*.json')):
    body = json.loads(path.read_text(encoding='utf-8-sig'))
    body['model'] = connection['model']
    effort = route['effort']
    body.pop('thinking', None)
    body.pop('reasoning_effort', None)
    if effort != 'default':
        body['reasoning_effort'] = effort
        if connection['format'] == 'deepseek':
            body['thinking'] = {'type': 'disabled' if effort == 'none' else 'enabled'}
    if connection['format'] == 'openai':
        body['max_completion_tokens'] = body.pop('max_tokens', 16384)
    for attempt in range(3 if path.stem == 'remove' else 1):
        request = urllib.request.Request(connection['upstream'].rstrip('/') + '/chat/completions',
            data=json.dumps(body).encode(), headers={'Authorization': 'Bearer ' + connection['key'], 'Content-Type': 'application/json'})
        try:
            with urllib.request.urlopen(request, timeout=240) as response:
                value = json.load(response)
            message = value['choices'][0]['message']
            tools = message.get('tool_calls', [])
            plan = {} if tools else json.loads(message.get('content') or '{}')
            if len(tools) == 1 and tools[0].get('function', {}).get('name') == 'submit_plan':
                plan = json.loads(tools[0]['function']['arguments'])
                tools = []
            actions = plan.get('actions', [])
            if path.stem.startswith('remove'):
                passed = not tools and len(actions) == 1 and actions[0].get('kind') == 'remove_widget' and actions[0].get('target') == 'custom-1'
            elif path.stem == 'recall':
                passed = not tools and not actions and '蓝鲸七号' in plan.get('reply', '')
            else:
                passed = not tools and not actions and bool(plan.get('reply')) and plan.get('task_complete') is True
                if path.stem in ('topic', 'new'):
                    passed = passed and ('60' in plan['reply'] or '六十' in plan['reply'])
            results.append({'case': path.stem, 'sample': attempt, 'passed': passed, 'plan': plan,
                            'tools': [t.get('function', {}) for t in tools], 'usage': value.get('usage')})
        except Exception as error:
            results.append({'case': path.stem, 'sample': attempt, 'passed': False, 'error': type(error).__name__})
output.write_text(json.dumps({'model': connection['model'], 'effort': effort, 'results': results}, ensure_ascii=False, indent=2))
print(json.dumps({'passed': sum(r['passed'] for r in results), 'total': len(results)}, ensure_ascii=False))
sys.exit(0 if all(r['passed'] for r in results) else 1)
