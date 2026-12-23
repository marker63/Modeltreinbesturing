import json, networkx as nx, matplotlib
matplotlib.use('Agg'); import matplotlib.pyplot as plt
K='/mnt/user-data/uploads/Marco/Voltooide verkenningen/baankaart_2026-12-23_0816.json'
b=json.load(open(K,encoding='utf-8-sig'))
# sectielengtes (cm) uit "Sectie- en bloklengtes 8-12.pdf" (gemeten door de verkenner)
L={1:38,9:71,10:36,4:35,11:124,12:65,5:61,13:68,14:56,8:80,15:49,16:42,26:42,25:167,17:42,20:42,27:173,28:40,21:42,29:174,30:42,24:34,129:49}
blok={m['Nummer']:m.get('DinamoBlok') for m in b['Melders']}
# overgangen met minstens 2 keer gereden (129 -> 9 achteruit is een valse overgang, #634)
og=[(o['Van'],o['Naar'],o['Richting']) for o in b['Overgangen'] if o['AantalKeer']>=2]
# knopen = de uiteinden van de secties: (melder,'V') = vooruit-kant, (melder,'A') = achteruit-kant.
# Elke overgang wordt een kort verbindingsstuk (wissel/kruising, geen melder) tussen twee uiteinden; zo wordt een wissel een uiteinde met 2 verbindingen.
G=nx.Graph()
for m,l in L.items(): G.add_edge((m,'A'),(m,'V'),melder=m,weight=l)
for x,y,r in og:
    a1,a2=((x,'V'),(y,'A')) if r=='Vooruit' else ((x,'A'),(y,'V'))
    if not G.has_edge(a1,a2): G.add_edge(a1,a2,melder=None,weight=30)
f=lambda k:k
# graad per knoop: 2 = gewone verbinding, 3 = wissel, 4+ = kruising/kruiswissel
pos=nx.kamada_kawai_layout(G,weight='weight')
# wissels aan hun knoop: wissel 'na melder M (richting)' ligt aan die kant van M
wk={}
for w in b['Wissels']:
    for ob in w['Waarnemingen']:
        k=(ob['NaMelder'],'V' if ob['Richting']=='Vooruit' else 'A')
        # van achteren bereden (één stand = kortsluiting): de wissel ligt aan de binnenkomstkant van de melder (#426)
        if G.degree(k)<3: k=(ob['NaMelder'],'A' if k[1]=='V' else 'V')
        wk.setdefault(k,set()).add(w['Adres'])
kleur=plt.cm.tab20.colors
fig,ax=plt.subplots(figsize=(16,11))
for a,c,d in G.edges(data=True):
    m=d['melder']; (x1,y1),(x2,y2)=pos[a],pos[c]
    if m is None: ax.plot([x1,x2],[y1,y2],lw=2.5,color='black',zorder=1); continue
    ax.plot([x1,x2],[y1,y2],lw=7,color=kleur[(blok.get(m) or 0)%20],solid_capstyle='round',zorder=1)
    ax.text((x1+x2)/2,(y1+y2)/2,f"{m}\n{L[m]} cm",ha='center',va='center',fontsize=9,zorder=3,
            bbox=dict(boxstyle='round,pad=0.2',fc='white',ec='grey',lw=0.5))
for k,(x,y) in pos.items():
    g=sum(1 for n in G[k] if G[k][n]['melder'] is None)
    if g>=2 or k in wk:
        ax.plot(x,y,'o',ms=11,color='dimgrey',zorder=2)
        if k in wk: ax.text(x,y+0.03,'W '+'+'.join(map(str,sorted(wk[k]))),ha='center',fontsize=10,color='darkred',weight='bold',zorder=4)
from matplotlib.patches import Patch
ax.legend(handles=[Patch(color=kleur[i%20],label=f'blok {i}') for i in sorted({v for v in blok.values() if v})],loc='lower right',ncol=3,fontsize=9)
ax.set_title('Proeftekening Miniworld-baan uit de verkenning van 23-12 (melder, sectielengte; W = wisseladres(sen) bij die knoop)\nAlleen de verbindingen zijn zeker; de vorm is berekend uit de lengtes, niet de echte ligging',fontsize=12)
ax.set_aspect('equal'); ax.axis('off'); plt.tight_layout(); plt.savefig('/home/claude/tekening/baantekening_poging1.png',dpi=110)
print('knopen',G.number_of_nodes(),'secties',G.number_of_edges(),'graad',sorted(dict(G.degree()).values()))
print('wissels per knoop',{str(k):v for k,v in wk.items()})
