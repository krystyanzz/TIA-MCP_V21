"""Offline checks for the specific SCL subset exported by Project1. No PLC connection."""
import ast
import operator
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parent
OPS = {ast.Add: operator.add, ast.Sub: operator.sub, ast.Mult: operator.mul,
       ast.Div: operator.truediv, ast.Eq: operator.eq, ast.Lt: operator.lt,
       ast.Gt: operator.gt, ast.LtE: operator.le, ast.GtE: operator.ge}


def expression(text, env):
    if text == 'LIMIT(MN := 0.0, IN := #Fraction, MX := 1.0)':
        return min(1.0, max(0.0, env['Fraction']))
    text = text.replace('REAL#', '').replace('#', '')
    text = re.sub(r'(?<![<>])=', '==', text)
    for word in ['TRUE', 'FALSE', 'OR', 'AND', 'NOT']:
        text = re.sub(r'\b' + word + r'\b', word.capitalize() if word in ('TRUE', 'FALSE') else word.lower(), text)

    def walk(node):
        if isinstance(node, ast.Constant) and isinstance(node.value, (bool, float, int)):
            return node.value
        if isinstance(node, ast.Name):
            return env[node.id]
        if isinstance(node, ast.UnaryOp) and isinstance(node.op, ast.Not):
            return not walk(node.operand)
        if isinstance(node, ast.BoolOp):
            return (all if isinstance(node.op, ast.And) else any)(walk(v) for v in node.values)
        if isinstance(node, ast.Compare) and len(node.ops) == 1:
            return OPS[type(node.ops[0])](walk(node.left), walk(node.comparators[0]))
        if isinstance(node, ast.BinOp):
            return OPS[type(node.op)](walk(node.left), walk(node.right))
        raise ValueError(text)
    return walk(ast.parse(text.strip(), mode='eval').body)


def scan(block, env):
    code = (ROOT / (block + '.s7dcl')).read_text(encoding='utf-8-sig')
    body = code.split('NETWORK', 1)[1].split('END_NETWORK')[0]
    stack = []
    active = True
    for raw in body.splitlines():
        line = raw.split('//')[0].strip().rstrip(';')
        if not line:
            continue
        if line.startswith(('IF ', 'ELSIF ')):
            if line.startswith('IF '):
                stack.append([active, False])
            parent, taken = stack[-1]
            active = parent and not taken and expression(line.split(' ', 1)[1].removesuffix(' THEN'), env)
            stack[-1][1] |= active
        elif line == 'ELSE':
            active = stack[-1][0] and not stack[-1][1]
        elif line == 'END_IF':
            active = stack.pop()[0]
        elif active:
            key, expr = line.split(' := ', 1)
            assert key.startswith('#')
            env[key[1:]] = expression(expr, env)
    assert not stack
    return env


for raw, expected, outside in [(-1, 0, True), (0, 0, False), (13824, 50, False),
                               (27648, 100, False), (28000, 100, True)]:
    v = scan('ScaleTank18', dict(RawInput=raw, UseCustomRange=False))
    assert (v['ScaledValue'], v['OutsideRange'], v['BadRange']) == (expected, outside, False)
for hi, bad, expected in [(0, True, 0), (200, False, 15)]:
    v = scan('ScaleTank18', dict(RawInput=100, UseCustomRange=True, CustomRawLow=0,
                                 CustomRawHigh=hi, CustomEngLow=10, CustomEngHigh=20))
    assert (v['BadRange'], v['ScaledValue']) == (bad, expected)

for high in (False, True):
    for fault in (False, True):
        v = scan('Matrix18', dict(LevelHigh=high, PumpFault=fault))
        assert (v['StopFill'], v['Indication']) == (high or fault, fault)

state = dict(DemandMemory=False, TripMemory=False, StartArmed=False, ElapsedMs=0)
cases = [
    # start, stop, permission, feedback, reset, cycle, demand, trip
    (1,0,1,0,0,1000,0,0), (0,0,1,0,0,1000,0,0), (1,0,1,0,0,1000,1,0),
    (1,0,1,0,0,1000,1,0), (1,0,1,0,0,1000,0,1), (1,0,1,0,1,1000,0,1),
    (0,0,1,0,1,1000,0,0), (1,0,1,0,0,1000,0,0), (0,0,1,0,0,1000,0,0),
    (1,0,1,0,0,1000,1,0), (0,0,1,1,0,1000,1,0), (0,0,0,1,0,1000,0,0),
    (1,0,1,0,0,1000,0,0), (0,0,1,0,0,1000,0,0), (1,1,1,0,0,1000,0,0),
    (0,0,1,0,0,1000,0,0), (1,0,1,0,0,1000,1,0), (0,0,1,0,0,0,0,0)]
for i, (start, stop, permit, feedback, reset, ms, demand, trip) in enumerate(cases):
    state.update(StartRequest=bool(start), StopRequest=bool(stop), Permitted=bool(permit),
                 RunFeedback=bool(feedback), ResetRequest=bool(reset), CycleMs=ms)
    scan('Pump18', state)
    assert (state['RunDemand'], state['TripActive']) == (demand, trip), (i, state)
print("PASS: 7 scaling cases, 4 matrix combinations, 18 motor scans. Offline SCL subset only.")
