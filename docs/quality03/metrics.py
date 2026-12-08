from collections import Counter
from pathlib import Path
import json, math, re, subprocess
repo=Path(__file__).resolve().parents[2]
# Строка считается одним операндом. Вызовы, присваивания и ветвления учитываются как операторы.
token=re.compile(r'\$?"(?:\\.|[^"\\])*"|!=|==|\|\||&&|[A-Za-z_]\w*|\d+|[+?:=]')
def measure(ref):
    src=subprocess.check_output(['git','-C',str(repo),'show',ref+':CoWorkly/Data/DatabaseBootstrap.cs']).decode()
    body=src.split('public static string? StartContainer(string composeDirectory)',1)[1].split('\n        }',1)[0]
    ops, vals=Counter(),Counter()
    for line in body.splitlines():
        if line.strip().startswith('//'): continue
        for m in token.finditer(line):
            x=m.group()
            if x=='var': continue
            if x in ('if','return','!=','==','||','&&','+','?',':','=') or line[m.end():].lstrip().startswith('(') and x not in ('var',):
                ops[x]+=1
            else: vals[x]+=1
    a,b=len(ops),len(vals); A,B=sum(ops.values()),sum(vals.values())
    V=(A+B)*math.log2(a+b); D=a*B/(2*b)
    return dict(ref=ref,operators=ops,operands=vals,n1=a,n2=b,N1=A,N2=B,n=a+b,N=A+B,V=V,D=D,E=D*V,B=V/3000,CC=1+ops['if']+ops['||']+ops['&&'])
if __name__=='__main__':
    print(json.dumps([measure('87b3f8d'),measure('7217612')],ensure_ascii=False,indent=2))

