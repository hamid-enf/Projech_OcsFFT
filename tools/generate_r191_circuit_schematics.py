#!/usr/bin/env python3
"""Generate R191 pin-level circuit schematics (wires, symbols, IC pin numbers).
Uses matplotlib only. Run from any directory; outputs docs/schematics/R191/.
"""
from pathlib import Path
from textwrap import wrap
import matplotlib
matplotlib.use('Agg')
import matplotlib.pyplot as plt
from matplotlib.patches import Rectangle, Polygon, Circle
from matplotlib.backends.backend_pdf import PdfPages

OUT=Path(__file__).resolve().parents[1]/'docs'/'schematics'/'R191'
OUT.mkdir(parents=True,exist_ok=True)
C={'ink':'#162536','blue':'#145da0','green':'#237a57','red':'#ad3939','gold':'#a96600','purple':'#6741a5','grey':'#536273','pale':'#f4f7fa'}

def sheet(title,sub,n):
 f,ax=plt.subplots(figsize=(16.54,11.69)); ax.set_xlim(0,160); ax.set_ylim(0,110); ax.axis('off')
 ax.add_patch(Rectangle((2,2),156,106,fill=False,lw=1.1,edgecolor=C['ink']))
 ax.text(6,104,title,fontsize=15.2,weight='bold',color=C['ink'],va='top')
 ax.text(6,99.5,sub,fontsize=8.7,color=C['grey'],va='top'); ax.plot([5,155],[96,96],color=C['blue'],lw=1)
 ax.text(6,4,f'R191 • wiring schematic • {n}/8 • 2026-10-27',fontsize=7,color=C['grey'],va='bottom')
 ax.text(154,4,'Design freeze candidate — CAD/ERC, SPICE & bench validation required',fontsize=6.7,color=C['red'],ha='right',va='bottom')
 return f,ax

def W(ax,x1,y1,x2,y2,c=None,lw=1.15): ax.plot([x1,x2],[y1,y2],color=c or C['ink'],lw=lw,solid_capstyle='round')
def D(ax,x,y): ax.add_patch(Circle((x,y),.48,color=C['ink'],zorder=5))
def lab(ax,x,y,s,c=None,ha='left',fs=7): ax.text(x,y,s,fontsize=fs,color=c or C['blue'],ha=ha,va='center',weight='bold',bbox=dict(facecolor='white',edgecolor='none',pad=.25))
def R(ax,x1,y1,x2,y2,name,val,vertical=False):
 if vertical:
  ym=(y1+y2)/2; W(ax,x1,y1,x1,ym+1.7); ax.add_patch(Rectangle((x1-1.25,ym-1.7),2.5,3.4,fc='white',ec=C['ink'],lw=1)); W(ax,x1,ym-1.7,x2,y2); ax.text(x1+2,ym,f'{name} {val}',fontsize=6.8,va='center',color=C['ink'])
 else:
  xm=(x1+x2)/2; W(ax,x1,y1,xm-2,y1); ax.add_patch(Rectangle((xm-2,y1-1.15),4,2.3,fc='white',ec=C['ink'],lw=1)); W(ax,xm+2,y1,x2,y2); ax.text(xm,y1+1.7,f'{name} {val}',ha='center',va='bottom',fontsize=6.5,color=C['ink'])
def ground(ax,x,y,label='AGND'):
 W(ax,x,y,x,y-2); W(ax,x-2,y-2,x+2,y-2); W(ax,x-1.3,y-2.8,x+1.3,y-2.8); W(ax,x-.6,y-3.5,x+.6,y-3.5); lab(ax,x+3,y-2.5,label,C['grey'],fs=6.4)
def op(ax,x,y,ref,pintext,plusnet,minusnet,outnet,rail='+9VA/−9VA'):
 # x/y is triangle left/bottom. + at y+2, - at y+8
 ax.add_patch(Polygon([(x,y),(x,y+10),(x+13,y+5)],closed=True,fc='#fffdf6',ec=C['gold'],lw=1.3))
 ax.text(x+3.4,y+8,'−',fontsize=9,color=C['red'],weight='bold',ha='center'); ax.text(x+3.4,y+2,'+',fontsize=9,color=C['green'],weight='bold',ha='center')
 W(ax,x-5,y+8,x,y+8); lab(ax,x-5,y+8,minusnet,C['red'],ha='right',fs=6.3)
 W(ax,x-5,y+2,x,y+2); lab(ax,x-5,y+2,plusnet,C['green'],ha='right',fs=6.3)
 W(ax,x+13,y+5,x+19,y+5); lab(ax,x+19,y+5,outnet,C['blue'],fs=6.5)
 ax.text(x+6.5,y+11.3,f'{ref}: {pintext}',ha='center',fontsize=6.3,color=C['grey'])
 ax.text(x+6.5,y-.9,rail,ha='center',fontsize=6.1,color=C['grey'])
def icbox(ax,x,y,w,h,ref,title,fs=6.4):
 ax.add_patch(Rectangle((x,y),w,h,fc='#f7f4fb',ec=C['purple'],lw=1.3)); ax.text(x+w/2,y+h-2,title,ha='center',va='top',fontsize=7.4,weight='bold',color=C['ink']); ax.text(x+w/2,y+h-5.5,ref,ha='center',fontsize=6.3,color=C['grey'])
def pinleft(ax,x,y,num,name,net=None):
 W(ax,x-4,y,x,y); ax.text(x-4.5,y,f'{num} {name}',ha='right',va='center',fontsize=6.1,color=C['ink']);
 if net: lab(ax,x-4,y-1.35,net,C['blue'],ha='right',fs=5.9)
def pinright(ax,x,y,num,name,net=None):
 W(ax,x,y,x+4,y); ax.text(x+4.5,y,f'{num} {name}',ha='left',va='center',fontsize=6.1,color=C['ink']);
 if net: lab(ax,x+4,y-1.35,net,C['blue'],fs=5.9)
def textnote(ax,x,y,w,h,title,items,fs=6.7):
 ax.add_patch(Rectangle((x,y),w,h,fc='#fbfcfd',ec='#9aa6b3',lw=.7)); ax.text(x+2,y+h-1.6,title,fontsize=fs+.8,weight='bold',va='top',color=C['ink'])
 cur=y+h-4.3; chars=int(w*1.55)
 for item in items:
  for row in wrap(item,width=max(26,chars),break_long_words=False,break_on_hyphens=False):
   ax.text(x+2,cur,row,fontsize=fs,color=C['grey'],va='top'); cur-=2.0

def save(f,n,pdf):
 p=OUT/n
 f.savefig(p.with_suffix('.png'),dpi=190,bbox_inches='tight')
 svg=p.with_suffix('.svg'); f.savefig(svg,bbox_inches='tight')
 # Matplotlib writes intentional path-continuation spaces at line ends; trim
 # them so the committed SVGs pass git diff --check without changing XML data.
 svg.write_text('\n'.join(line.rstrip() for line in svg.read_text(encoding='utf-8').splitlines())+'\n',encoding='utf-8')
 pdf.savefig(f,bbox_inches='tight'); plt.close(f)

def dac_internal(pdf):
 f,ax=sheet('DAC-01 | STM32H743 INTERNAL DAC → ±5 V OUTPUT AFE','One complete channel shown; duplicate the same network for PA5/DAC1_OUT2. All circuitry after the MCU pin is on a removable analog board.',1)
 # Input/header
 ax.add_patch(Rectangle((7,56),18,12,fc='#f6f2fb',ec=C['purple'],lw=1.1)); ax.text(16,65,'J1 MCU DAC',ha='center',fontsize=7.1,weight='bold'); ax.text(16,61.5,'PA4 / DAC1_OUT1',ha='center',fontsize=6.4); ax.text(16,58.5,'AGND',ha='center',fontsize=6.2)
 W(ax,25,62,32,62); R(ax,32,62,41,62,'R1','1kΩ'); W(ax,41,62,49,62); lab(ax,49,62,'VDAC_A',C['green'],ha='right',fs=6.2)
 # amp exact pin topology
 op(ax,55,56,'U1A','NE5532 DIP-8: 1 OUT, 2−, 3+','VDAC_A','FB_A','AMP_A','pin8=+9VA, pin4=−9VA')
 # feedback from output node via Rf to inverting pin
 W(ax,74,61,81,61); D(ax,81,61); W(ax,81,61,81,79); W(ax,81,79,75,79); R(ax,75,79,58,79,'R2 20.0kΩ','1%'); W(ax,58,79,50,79); W(ax,50,79,50,64); W(ax,50,64,55,64); D(ax,50,64)
 # Rg from minus input to reference
 W(ax,50,64,50,61); W(ax,50,61,50,58); ax.add_patch(Rectangle((48.75,53),2.5,5,fc='white',ec=C['ink'],lw=1)); W(ax,50,53,50,50); lab(ax,46,55.5,'R3 9.85kΩ 0.1%',C['ink'],ha='right',fs=5.7); lab(ax,50,48,'VREF_A = 2.463V',C['gold'],ha='center',fs=6.2)
 # output path
 R(ax,81,61,91,61,'R4','100Ω'); W(ax,91,61,105,61); lab(ax,105,61,'OUT_A → J2 BNC',C['blue'],fs=5.6)
 # Reference and supply netlist panel
 ax.add_patch(Rectangle((114,57),38,30,fc='#fffaf1',ec=C['gold'],lw=1.1)); ax.text(133,84.5,'REFERENCE / POWER',ha='center',fontsize=7.5,weight='bold')
 for i,t in enumerate(['J3: +9VA / AGND / −9VA','U1 pin8=+9VA; pin4=−9VA','REF5025 → 2.500V','R5=100kΩ top; R6=1.5kΩ bottom','U2 TLV2371 buffer → VREF_A/B','Local 100nF + 4.7µF per IC']): ax.text(117,80-i*3.3,t,fontsize=6.0,color=C['ink'],va='top')
 ax.add_patch(Rectangle((114,35),38,16,fc='#fff6f4',ec=C['red'],lw=1)); ax.text(133,48.5,'OUTPUT PROTECTION',ha='center',fontsize=7.1,weight='bold')
 ax.text(117,45,'BAT54S clamps to ±9VA at OUT node',fontsize=5.8); ax.text(117,41.5,'Optional PTC; SMBJ12CA at connector',fontsize=5.8); ax.text(117,38,'DC default; AC via 10µF + 1MΩ bleed',fontsize=5.7)
 # second channel mapping
 ax.add_patch(Rectangle((7,27),99,19,fc='#f4f7fa',ec='#9aa6b3',lw=.8)); ax.text(9,43.5,'CHANNEL B REPEAT / PHYSICAL PINOUT',fontsize=7,weight='bold',color=C['ink'])
 ax.text(9,39.5,'PA5/DAC1_OUT2 → R11 1k → U1B pin5(+); pin6(−) ← R12 20k ← pin7(OUT); pin6 → R13 9.85k → VREF_A.',fontsize=6.1)
 ax.text(9,35.5,'U1 NE5532 DIP-8 pinout: 1 OUTA, 2 −A, 3 +A, 4 V−; 5 +B, 6 −B, 7 OUTB, 8 V+.',fontsize=6.1)
 ax.text(9,31.5,'BNC output per channel: U1 OUT → 100Ω → BNC centre; BNC shell → chassis/AGND at one designed tie only.',fontsize=6.1)
 textnote(ax,7,8,145,14,'TRANSFER / SAFE OPERATING ENVELOPE',[
  'VOUT=(1+20k/9.85k)·VDAC−(20k/9.85k)·2.463 ≈ 3.030·VDAC−5.000V; 0/1.65/3.3V maps approximately −5/0/+5V.',
  'Internal STM32 DAC is 12-bit; current firmware supports periodic tables via SetDacWaveform/SetDacSync and Signal Lab. Planner ceiling is 1MS/s; verify the AFE distortion, load and sustained rate on bench.',
  'NE5532 ±9V, load ≥1kΩ; 100kHz full-scale is a bench target, not guaranteed. No 50Ω load, mains, or unknown field wiring.'
 ],fs=6.0)
 save(f,'01_DAC_Internal_Wired.pdfpage',pdf)

def dac_external(pdf):
 f,ax=sheet('DAC-02 | MCP4922 DUAL EXTERNAL DAC → TWO ±5 V OUTPUTS','U1 MCP4922-E/P PDIP-14 pin map and one complete output amplifier channel shown. Copy the channel-B network; SPI host remains a future isolated adapter, not a claimed H743 firmware feature.',2)
 # U1 actual pin number / signal box
 icbox(ax,7,47,44,42,'U1','MCP4922-E/P • PDIP-14')
 left=[(82,1,'VDD','+5VD'),(77,2,'NC','OPEN'),(72,3,'/CS','SPI_CS'),(67,4,'SCK','SPI_SCK'),(62,5,'SDI','SPI_MOSI'),(57,6,'NC','OPEN'),(52,7,'NC','OPEN')]
 right=[(82,14,'VOUTA','DACA'),(77,13,'VREFA','+2V500'),(72,12,'VSS','AGND'),(67,11,'VREFB','+2V500'),(62,10,'VOUTB','DACB'),(57,9,'/SHDN','+5VD'),(52,8,'/LDAC','AGND')]
 for yy,no,nm,net in left: pinleft(ax,7,yy,no,nm,net)
 for yy,no,nm,net in right: pinright(ax,51,yy,no,nm,net)
 # Supply pin is explicit; local bypass is listed below without crossing pin fanout.
 W(ax,4,82,7,82); lab(ax,4,84,'+5VD',C['blue'],fs=5.8)
 # host adapter nets are listed in a separate small panel below the circuit.
 # one exact output A stage, op amp input and feedback
 # output amp symbol has minus y=74, plus y=68, output y=71
 op(ax,91,66,'U2A','NE5532 DIP-8: pin1 OUT,2−,3+','DACA via R1','FB_A','OUT_A','pin8=+9VA, pin4=−9VA')
 # DAC VOUTA -> plus input via R1
 W(ax,55,82,61,82); lab(ax,55,84,'U1 pin14 VOUTA',C['green'],ha='left',fs=5.6); R(ax,61,82,77,82,'R1','1kΩ'); W(ax,77,82,77,68); W(ax,77,68,86,68); W(ax,86,68,91,68)
 # feedback Rf and Rg around minus node
 D(ax,86,74); W(ax,86,74,86,86); W(ax,86,86,92,86); R(ax,92,86,105,86,'R2','10.0kΩ'); W(ax,105,86,116,86); W(ax,116,86,116,71); W(ax,110,71,116,71); D(ax,116,71)
 W(ax,86,74,86,58); R(ax,86,58,86,50,'R3','10.0kΩ',True); W(ax,86,50,86,46); lab(ax,86,44,'VREF_5V',C['gold'],ha='center',fs=6.0)
 # amplifier output series isolation to external connector; branch feedback from same pin
 W(ax,110,71,123,71); R(ax,123,71,132,71,'R4','100Ω'); W(ax,132,71,146,71); lab(ax,146,71,'J2 BNC A',C['blue'],ha='right',fs=6.2); lab(ax,146,67,'centre OUT_A; shell AGND',C['grey'],ha='right',fs=5.4)
 # Channel B repeats the same electrical topology; details stay outside the package-pin fanout.
 ax.text(8,43,'Channel B: U1 p10→1k→U2B p5(+); p6(−)↔p7(OUT) via 10k; p6→10k→VREF_5V.',fontsize=5.3,color=C['ink'])
 ax.text(8,39,'U2B p7→100Ω→J3 BNC B. NE5532: p8=+9VA, p4=−9VA; 100nF + 4.7µF bypass.',fontsize=5.3,color=C['ink'])
 ax.text(8,35,'MCP4922: p1 +5VD/p12 AGND; p13/11=2.5V; p8 LDAC=0; p9 SHDN=1; NC p2/6/7.',fontsize=5.15,color=C['ink'])
 ax.text(8,30,'J1 HOST: +3V3/GND/SCK/MOSI/CS; /CS 10k pull-up; external adapter and ownership TBD.',fontsize=5.1,color=C['grey'])
 # Vref generator nets with supply rail caution
 ax.add_patch(Rectangle((7,8),70,17,fc='#fffaf1',ec=C['gold'],lw=1)); ax.text(42,22,'REFERENCE SOURCE / OFFSET',ha='center',fontsize=6.8,weight='bold'); ax.text(9,18,'REF5025AIDR p2=+5VD, p4=AGND, p6=2.5V; p5→1µF; p1/8 DNC; p3 TEMP open; p7 NC.',fontsize=5.25); ax.text(9,14,'VIN=2.7–18V per TI; +9VA is legal, but +5VD chosen for reference isolation.',fontsize=5.35); ax.text(9,10,'U3A TL072: p3=2.5V; Rf=Rg=10k; p1→p2; p2→AGND; p1=5V; p8/4=±9VA.',fontsize=5.15)
 ax.add_patch(Rectangle((82,8),73,17,fc='#fbfcfd',ec='#9aa6b3',lw=.7)); ax.text(84,21,'TRANSFER / RATE / SUPPORT',fontsize=6.8,weight='bold'); ax.text(84,17,'U1 gain 2×; VREF=2.5V → 0..5V; U2 VOUT=2·VDAC−5V.',fontsize=5.6); ax.text(84,13,'12-bit. 4.5µs typical settle; update limit ≈220k/s at best-case settling,',fontsize=5.4); ax.text(84,9,'but low-distortion sine limit lower. External-DAC firmware not supported.',fontsize=5.4,color=C['red'])
 save(f,'02_DAC_External_MCP4922_Wired.pdfpage',pdf)

def adc_internal(pdf):
 f,ax=sheet('ADC-01 | ±5 / ±15 / ±24 V INPUT → H743 INTERNAL ADC','Complete one-channel circuit; copy the repeated input network for PA3/ADC1, PA6/ADC2 and PF7/ADC3. Selector must be break-before-make.',3)
 # connector and protected source bus
 ax.add_patch(Circle((7,75),1.2,fill=False,ec=C['red'],lw=1.1)); lab(ax,7,79,'J1 BNC centre',C['red'],ha='center',fs=6.2); W(ax,8.2,75,14,75); R(ax,14,75,22,75,'RIN','1kΩ/0.5W'); W(ax,22,75,26,75); W(ax,26,84,26,61); W(ax,26,84,30,84); W(ax,26,74,30,74); W(ax,26,64,30,64); lab(ax,26,88,'VIN bus',C['red'],ha='center',fs=6)
 # three actual divider branch networks
 for y,rt,rb,name in [(84,'931k','61.9k','±24V'),(74,'900k','100k','±15V'),(64,'700k','300k','±5V')]:
  R(ax,30,y,40,y,'RT',rt); W(ax,40,y,44,y); D(ax,44,y); W(ax,44,y,50,y); lab(ax,46,y+2.1,name,C['blue'],ha='center',fs=5.8)
  W(ax,44,y,44,y-2); R(ax,44,y-2,44,y-8,'RB',rb,True); W(ax,44,y-8,44,y-10); ground(ax,44,y-10,'AGND')
 # selector represented by a physical BBM range switch symbol box with numbered throws
 ax.add_patch(Rectangle((53,59),19,31,fc='#f3f8fc',ec=C['blue'],lw=1.1)); ax.text(62.5,87.5,'S1 RANGE',ha='center',fontsize=6.9,weight='bold'); ax.text(62.5,84,'1P3T BBM',ha='center',fontsize=5.8)
 for yy,nm in [(82,'±24'),(74,'±15'),(66,'±5')]:
  W(ax,50,yy,55,yy); ax.add_patch(Circle((55,yy),.5,color=C['ink'])); ax.text(58,yy,nm,fontsize=5.7,va='center')
 W(ax,62,59,62,56); W(ax,62,56,76,56); lab(ax,76,56,'VDIV',C['blue'],fs=6.3)
 # TL072 voltage follower buffer
 op(ax,82,65,'U2A','TL072: pins 1 OUT,2−,3+','VDIV','BUF_DIV','BUF_DIV','pin8=+9VA,pin4=−9VA')
 W(ax,101,70,106,70); W(ax,106,70,106,75); W(ax,106,75,77,75); W(ax,77,75,77,73); W(ax,77,73,82,73); D(ax,77,75)
 # VBIAS reference block; output net to second resistor
 ax.add_patch(Rectangle((79,42),25,11,fc='#fffaf1',ec=C['gold'],lw=1)); ax.text(91.5,50,'VBIAS = 1.650V',ha='center',fontsize=6.7,weight='bold'); ax.text(91.5,46.5,'+3V3A—10k—●—10k—AGND',ha='center',fontsize=5.8); ax.text(91.5,43.5,'U3A TLV2372 follower',ha='center',fontsize=5.6)
 # U3B level shift: plus divider and feedback
 op(ax,118,59,'U3B','TLV2372: pins 7 OUT,6−,5+','VPLUS','FB_ADC','VADC','pin8=+3V3A,pin4=AGND')
 # plus averaging network: BUF_DIV -> 10k -> node -> 10k -> VBIAS; node to + input
 W(ax,103,62,107,62); R(ax,107,62,113,62,'R7','10k'); W(ax,113,62,118,62); D(ax,113,62); W(ax,113,62,113,57); R(ax,113,57,107,57,'R8','10k'); W(ax,107,57,103,57); lab(ax,103,62,'BUF_DIV',C['green'],ha='right',fs=5.7); lab(ax,103,57,'VBIAS',C['gold'],ha='right',fs=5.7)
 # feedback Rf out to minus, Rg to ground
 W(ax,137,64,143,64); W(ax,143,64,143,78); W(ax,143,78,132,78); R(ax,132,78,119,78,'R9','10k'); W(ax,119,78,113,78); W(ax,113,78,113,67); W(ax,113,67,118,67); D(ax,113,67)
 W(ax,113,67,113,48); R(ax,113,48,113,42,'R10','10k',True); ground(ax,113,42,'AGND')
 # output series and ADC connector
 W(ax,137,64,141,64); R(ax,141,64,147,64,'RISO','47Ω'); W(ax,147,64,153,64); lab(ax,153,64,'J2 MCU ADC',C['purple'],ha='right',fs=6.4); lab(ax,153,60,'PA3 / PA6 / PF7',C['purple'],ha='right',fs=5.8)
 # CAA notation at ADC pin
 W(ax,150,64,150,54); ax.add_patch(Rectangle((148.5,50),3,2,fc='white',ec=C['ink'],lw=.9)); W(ax,150,50,150,47); ground(ax,150,47,'AGND'); lab(ax,153,51,'CAA 1nF',C['grey'],fs=5.5)
 textnote(ax,7,8,145,16,'RANGE EQUATIONS / CONSTRAINTS',[
  'Divider pairs: ±24V 931k/61.9k → ±1.497V; ±15V 900k/100k → ±1.500V; ±5V 700k/300k → ±1.500V. Effective input resistance ≈1MΩ.',
  'U2A buffers VDIV. U3A buffers 1.650V. R7/R8 make (VDIV+1.65)/2; U3B gain 2 via R9=R10=10k yields ADC=VDIV+1.65 ≈0.15..3.15V.',
  'U3 only +3V3A/GND. Add low-leakage clamps after RIN; SMBJ30CA is transient-only. RC 47Ω/1nF is a sampling-kickback damper, not an anti-alias filter. Validate acquisition settling at target rate.'
 ],fs=5.9)
 save(f,'03_ADC_Internal_H743_Wired.pdfpage',pdf)

def adc_external(pdf):
 f,ax=sheet('ADC-02A | AD7606B PARALLEL CAPTURE — PIN MAP / POWER','AD7606B Rev.B 64-lead LQFP. This sheet documents the exact host-interface pin assignments; FPGA/capture controller and PCB connector remain future designs.',4)
 # clear functional symbol with grouped pin-level nets
 icbox(ax,12,62,48,27,'U1','AD7606B • LQFP-64')
 ax.text(14,79,'pins 1..15: analog supply, control',fontsize=6.1,color=C['ink']); ax.text(14,75,'pins 16..33: parallel DB[15:0]',fontsize=6.1,color=C['ink']); ax.text(14,71,'pin23 VDRIVE; pins34..48 ref/rails',fontsize=5.8,color=C['ink'])
 ax.text(14,66,'pins49..64: 8 differential analog pairs',fontsize=5.8,color=C['ink'])
 # FPGA host header and explicit buses
 ax.add_patch(Rectangle((111,61),43,29,fc='#f3faf6',ec=C['green'],lw=1.1)); ax.text(132.5,86,'J2 HOST CAPTURE',ha='center',fontsize=7,weight='bold')
 for i,t in enumerate(['DB[15:0] ← U1 DB pins','CONVST → pin9; timer-paced','BUSY pin14 → capture input','RD pin12, /CS pin13 ← FPGA','FRSTDATA pin15 → sync input','+3V3IO / GND return']): ax.text(114,81-i*3.1,t,fontsize=5.8)
 W(ax,60,75,111,75); lab(ax,85,77,'16-bit parallel data bus',C['blue'],ha='center',fs=6.2); W(ax,60,69,111,69); lab(ax,85,71,'CONVST / BUSY / RD / CS',C['blue'],ha='center',fs=5.8)
 # left/center/right pin tables
 cols=[(6,49,'PINS 1–15 • POWER / CONTROL',[
 '1 AVCC→+5VA; 2 AGND→AGND','3 OS0, 4 OS1, 5 OS2→GND (no OS)','6 PAR/SER SEL→GND (parallel)','7 STBY→+3V3IO; 8 RANGE←S1','9 CONVST←timer; rising edge samples','10 WR→+3V3IO (unused in hardware mode)','11 RESET←active-high POR pulse','12 RD/SCLK←FPGA RD (active-low)','13 CS←FPGA CS (active-low)','14 BUSY→FPGA; 15 FRSTDATA→FPGA']),
 (56,49,'PINS 16–33 • DATA / LOGIC RAIL',[
 '16 DB0; 17 DB1; 18 DB2; 19 DB3','20 DB4; 21 DB5; 22 DB6','23 VDRIVE→+3V3IO (1.71–3.6V)','24 DB7/DOUTA; 25 DB8/DOUTB','26 AGND→AGND; 27 DB9/DOUTC','28 DB10/DOUTD; 29 DB11/SDI','30 DB12; 31 DB13; 32 DB14; 33 DB15','Pins 16–33: FPGA 3V3-compatible bus','Host input capacitance / timing must meet','AD7606B parallel timing; avoid long stubs']),
 (106,49,'PINS 34–48 • REFERENCE / POWER',[
 '34 REF SELECT→+3V3IO (internal ref)','35 AGND→AGND; 36 REGCAPA→1µF AGND','37,38 AVCC→+5VA; 39 REGCAPB→1µF','40 AGND→AGND; 41 REFIN/REFOUT→100nF','42,43,46 REFGND→AGND','44,45 REFCAPA/B tied; 10µF→AGND','47 AGND→AGND; 48 AVCC→+5VA','AVCC: 100nF at each rail pin + local 10µF','All six AVCC/AGND pin assignments per Rev.B'])]
 for x,w,title,items in cols:
  h=39; y=17; ax.add_patch(Rectangle((x,y),w,h,fc='#fbfcfd',ec='#9aa6b3',lw=.7)); ax.text(x+1.5,y+h-2,title,fontsize=6.0,weight='bold',va='top')
  yy=y+h-5
  for item in items: ax.text(x+1.5,yy,item,fontsize=5.35,va='top',color=C['ink']); yy-=2.75
 textnote(ax,6,8,148,11.5,'OPERATION / LIMITS',[
  'Hardware mode: PAR/SER low; OS0..2 low; WR high; STBY high; RANGE low selects ±5V, high selects ±10V. REF SELECT high enables internal 2.5V reference.',
  'RESET is active high: apply a full power-on reset pulse; do not label or wire it as RESET_N. This external ADC is not connected to unverified H743 GPIO.'
 ],fs=5.3)
 save(f,'04_ADC_External_AD7606B_PinMap.pdfpage',pdf)

def adc_external_afe(pdf):
 f,ax=sheet('ADC-02B | AD7606B INPUT CONDITIONING — ±5 / ±15 / ±24 V','One complete channel shown; replicate ×8 with matched, voltage-rated resistors. A ganged BBM switch selects both analog attenuation and the ADC RANGE pin.',5)
 # input connector, surge and series impedance
 ax.add_patch(Rectangle((6,69),19,13,fc='#fff6f4',ec=C['red'],lw=1)); ax.text(15.5,79,'J1 FIELD',ha='center',fontsize=6.8,weight='bold'); ax.text(15.5,74,'VIN_n / VIN_GND',ha='center',fontsize=5.8)
 W(ax,25,75,31,75); R(ax,31,75,39,75,'RIN','1kΩ'); W(ax,39,75,43,75); D(ax,43,75); lab(ax,43,78,'VIN_PROT',C['blue'],ha='center',fs=5.6)
 W(ax,15.5,69,15.5,65); ground(ax,15.5,65,'AGND (VIN_GND)')
 # transient-only TVS to chassis, series feed into selector
 W(ax,43,75,43,68); ax.add_patch(Rectangle((40,62),6,6,fc='white',ec=C['red'],lw=1)); ax.text(43,65,'TVS',ha='center',fontsize=5.3,color=C['red']); W(ax,43,62,43,58); ground(ax,43,58,'CHASSIS')
 W(ax,43,75,52,75); W(ax,52,79,52,50); lab(ax,52,77,'VIN_SAFE',C['blue'],ha='center',fs=5.7)
 # 3 paths: direct, medium and high. Each independent top resistor and bottom leg.
 # LOW direct via series resistor
 W(ax,52,79,63,79); lab(ax,63,79,'LOW ±5V',C['green'],fs=5.8); W(ax,63,79,81,79); R(ax,81,79,89,79,'R1','100Ω')
 # MID divider 333/667
 W(ax,52,69,63,69); R(ax,63,69,73,69,'R2','300kΩ'); W(ax,73,69,78,69); D(ax,78,69); W(ax,78,69,78,64); R(ax,78,64,78,58,'R3','680kΩ',True); ground(ax,78,58,'AGND'); W(ax,78,69,89,69); lab(ax,89,69,'MID ±15V→±10V',C['blue'],fs=5.5)
 # HIGH divider 583/417
 W(ax,52,50,63,50); R(ax,63,50,73,50,'R4','560kΩ'); W(ax,73,50,78,50); D(ax,78,50); W(ax,78,50,78,45); R(ax,78,45,78,39,'R5','432kΩ',True); ground(ax,78,39,'AGND'); W(ax,78,50,89,50); lab(ax,89,50,'HIGH ±24V→±10V',C['blue'],fs=5.5)
 # DP3T break-before-make range selector, path branches into common output
 ax.add_patch(Rectangle((100,46),23,38,fc='#f3f8fc',ec=C['blue'],lw=1.1)); ax.text(111.5,81,'S1 DP3T',ha='center',fontsize=6.8,weight='bold'); ax.text(111.5,77,'BBM only',ha='center',fontsize=5.5); ax.text(103,72,'A1 LOW',fontsize=5.5); ax.text(103,65,'A2 MID',fontsize=5.5); ax.text(103,58,'A3 HIGH',fontsize=5.5); ax.text(103,50,'A_COM→ADC',fontsize=5.5)
 W(ax,89,79,94,79); W(ax,94,79,94,72); W(ax,94,72,100,72); W(ax,89,69,96,69); W(ax,96,69,96,65); W(ax,96,65,100,65); W(ax,89,50,94,50); W(ax,94,50,94,58); W(ax,94,58,100,58); W(ax,123,50,130,50); W(ax,130,50,130,72); W(ax,130,72,136,72)
 # range switch pole B
 ax.add_patch(Rectangle((100,29),23,12,fc='#fffaf1',ec=C['gold'],lw=.9)); ax.text(111.5,38,'S1 pole B',ha='center',fontsize=6.1,weight='bold'); ax.text(111.5,34,'LOW→RANGE=0; MID/HIGH→1',ha='center',fontsize=5.3); ax.text(111.5,31,'pin 8, hardware mode',ha='center',fontsize=5.2)
 # filter and chip analog pin
 R(ax,136,72,143,72,'RISO','100Ω'); W(ax,143,72,150,72); lab(ax,150,72,'U1 pin49 V1',C['purple'],ha='right',fs=6.0)
 W(ax,147,72,147,62); ax.add_patch(Rectangle((145.5,58),3,2,fc='white',ec=C['ink'],lw=.9)); W(ax,147,58,147,54); ground(ax,147,54,'AGND'); lab(ax,151,58,'C1 1nF',C['grey'],fs=5.3)
 lab(ax,150,46,'pin50 V1GND→AGND',C['purple'],ha='right',fs=5.5)
 # range notes, channel table, safety
 ax.add_patch(Rectangle((6,23),90,17,fc='#f4f7fa',ec='#9aa6b3',lw=.8)); ax.text(8,37,'REPEAT ×8 — AD7606B ANALOG INPUT PINS',fontsize=6.3,weight='bold'); ax.text(8,33,'CH1 49/50; CH2 51/52; CH3 53/54; CH4 55/56; CH5 57/58; CH6 59/60; CH7 61/62; CH8 63/64.',fontsize=5.7); ax.text(8,28,'Each pair is Vn / VnGND. VnGND returns to AGND at a deliberate star point; no shared signal-return daisy chain.',fontsize=5.6)
 textnote(ax,6,8,148,12,'LIMITS / COMPONENT SELECTION',[
  'Including the AD7606B 5MΩ input: 300k/680k gives about ±9.99V at ±15V; 560k/432k gives about ±9.97V at ±24V. Use matched 0.1% low-tempco, voltage-rated parts and verify actual loading/switch leakage.',
  'SMBJ30CA is only a transient-to-chassis element, not continuous ±24V protection. This ADC accepts ±10V full scale; ±21V clamp is absolute/transient only. Switch ranges only while acquisition is stopped; validate settling and anti-alias filter before high-rate capture.'
 ],fs=5.5)
 save(f,'05_ADC_External_AD7606B_AFE.pdfpage',pdf)

def digital_input(pdf):
 f,ax=sheet('DIO-01 | DIGITAL INPUT — ONE COMPLETE CONDITIONED LANE ×7','External connector → selectable LOW/HIGH input network → Schmitt cleanup → approved Port-H pin. Only D0..D6 are routed; Port D is absent.',6)
 # input connector and branch resistor legs
 ax.add_patch(Rectangle((6,62),17,20,fc='#fff6f4',ec=C['red'],lw=1.1)); ax.text(14.5,79,'J1 FIELD',ha='center',fontsize=7,weight='bold'); ax.text(14.5,74,'pin n = Dn',ha='center',fontsize=6.3); ax.text(14.5,69,'pin 8 = DGND',ha='center',fontsize=6.0)
 W(ax,23,72,29,72); W(ax,29,82,29,62); lab(ax,29,85,'J1.Dn bus',C['red'],ha='center',fs=5.8)
 # LOW path row
 W(ax,29,80,34,80); R(ax,34,80,45,80,'R1','1kΩ / 1W'); W(ax,45,80,50,80); lab(ax,50,80,'LOW_NODE',C['blue'],fs=5.8)
 # HIGH path row and divider
 W(ax,29,65,34,65); R(ax,34,65,45,65,'R2','18kΩ'); W(ax,45,65,49,65); D(ax,49,65); lab(ax,49,68,'HIGH_NODE',C['blue'],ha='center',fs=5.7)
 W(ax,49,65,49,60); R(ax,49,60,49,54,'R3','4.7kΩ',True); ground(ax,49,54,'DGND')
 # S1 BBM selector and common output
 ax.add_patch(Rectangle((56,61),22,22,fc='#f3f8fc',ec=C['blue'],lw=1.1)); ax.text(67,80,'S1 BBM',ha='center',fontsize=6.8,weight='bold'); ax.text(59,75,'1 LOW',fontsize=5.8); ax.text(59,70,'2 HIGH',fontsize=5.8); ax.text(59,64,'COM OUT',fontsize=5.8)
 W(ax,50,80,56,75); W(ax,50,65,56,70); W(ax,78,65,83,65); lab(ax,83,65,'S1_COM',C['blue'],fs=5.8)
 # 1k limiter to clamp node, clamp and gate
 R(ax,83,65,92,65,'R4','1kΩ'); W(ax,92,65,99,65); D(ax,99,65); lab(ax,99,68,'CLAMP',C['blue'],ha='center',fs=5.7)
 W(ax,99,65,99,57); ax.add_patch(Polygon([(97.3,60),(100.7,60),(99,57.7)],closed=True,fc='white',ec=C['red'],lw=1)); W(ax,97.5,57,100.5,57,C['red']); W(ax,99,57,99,53); ground(ax,99,53,'DGND'); lab(ax,103,59,'DZ1 3.6V',C['red'],fs=5.6)
 # 74HC14 two actual pin-numbered gates
 ax.add_patch(Rectangle((108,59),18,14,fc='#fffaf1',ec=C['gold'],lw=1)); ax.text(117,69,'U1A 74HC14',ha='center',fontsize=6.4,weight='bold'); ax.text(117,64,'pin1 A → pin2 Y',ha='center',fontsize=5.7)
 W(ax,99,65,108,65); ax.add_patch(Rectangle((130,59),18,14,fc='#fffaf1',ec=C['gold'],lw=1)); ax.text(139,69,'U1B 74HC14',ha='center',fontsize=6.4,weight='bold'); ax.text(139,64,'pin3 A → pin4 Y',ha='center',fontsize=5.7); W(ax,126,65,130,65)
 W(ax,148,65,151,65); R(ax,151,65,155,65,'R5','100Ω'); W(ax,155,65,157,65); lab(ax,157,65,'PHx',C['purple'],ha='right',fs=6.3)
 # IC supply notes and mapping
 ax.add_patch(Rectangle((6,36),72,18,fc='#f4f7fa',ec='#9aa6b3',lw=.8)); ax.text(8,51,'74HC14 DIP-14 / Schmitt gate pinout',fontsize=6.8,weight='bold'); ax.text(8,47,'pin14=+3V3; pin7=DGND; 100nF per IC.',fontsize=6.0); ax.text(8,43,'Use 2 gates/lane; three packages cover seven lanes. 1.8V logic is NOT guaranteed.',fontsize=5.9); ax.text(8,39,'LOW 3.3/5V; HIGH 12/24V; range jumpers are break-before-make and never moved live.',fontsize=5.8)
 ax.add_patch(Rectangle((85,33),70,22,fc='#f7f4fb',ec=C['purple'],lw=1)); ax.text(120,52,'REPEAT ×7 — EXACT MCU CONNECTIONS',ha='center',fontsize=6.8,weight='bold')
 ax.text(89,47,'D0→PH8   D1→PH9   D2→PH11   D3→PH12',fontsize=6.0); ax.text(89,43,'D4→PH13  D5→PH14  D6→PH15   •   no PD pins',fontsize=6.0); ax.text(89,38,'U1A/B: gates D0; U1C/D D1; U1E/F D2; U2A/B D3; U2C/D D4; U2E/F D5; U3A/B D6.',fontsize=5.2)
 textnote(ax,6,8,149,17,'PROTECTION LIMITS',[
  'LOW path: R1 1kΩ/1W and DZ1 3.6V; a continuous +24V fault would be about 20.4mA / 0.42W in this one resistor. Seven simultaneous errors produce several watts; this is not a sustained-fault design.',
  'HIGH path: 18kΩ/4.7kΩ gives 12V→2.48V and 24V→4.97V before R4 clamp. BAV99 negative clamp is a low-leakage pair at CLAMP; verify its package pinout and diode orientation in the chosen SOT-23 datasheet.',
  'Not isolated, mains rated, automotive load-dump or surge certified. 20MS/s is the LA sample clock, not an analog bandwidth claim; test edge propagation/cable/load.'
 ],fs=5.8)
 save(f,'06_Digital_Input_Wired.pdfpage',pdf)

def digital_output(pdf):
 f,ax=sheet('DIO-02 | DIGITAL OUTPUT — SELECTABLE 3.3V / 5V LOGIC','One line shown; repeat 4 lanes. Two tri-state buffer ICs feed a break-before-make selector; never parallel their outputs. No load current flows through logic buffers.',7)
 # Connector and signal into A1 of both buffers
 ax.add_patch(Rectangle((6,67),24,18,fc='#f6f2fb',ec=C['purple'],lw=1)); ax.text(18,82,'J1 APPROVED PWM',ha='center',fontsize=6.8,weight='bold'); ax.text(18,77,'slot0..slot7',ha='center',fontsize=6.1); ax.text(18,72,'repeat selected 4',ha='center',fontsize=5.8)
 W(ax,30,76,37,76); W(ax,37,76,37,78); W(ax,37,78,42,78); W(ax,37,76,37,53); W(ax,37,53,42,53); D(ax,37,76)
 # Buffer IC symbols include real pin names and numbers
 ax.add_patch(Rectangle((42,67),38,22,fc='#f3f8fc',ec=C['blue'],lw=1.1)); ax.text(61,86,'U1 SN74LVC245A',ha='center',fontsize=6.8,weight='bold'); ax.text(61,82,'A1 p2 ← PWM; B1 p18 → S1.1',ha='center',fontsize=5.6); ax.text(61,77,'DIR p1=HIGH; /OE p19=10k pull-up',ha='center',fontsize=5.5); ax.text(61,72,'VCC p20=+3V3; GND p10=DGND',ha='center',fontsize=5.5)
 ax.add_patch(Rectangle((42,42),38,22,fc='#f3f8fc',ec=C['blue'],lw=1.1)); ax.text(61,61,'U2 SN74HCT245',ha='center',fontsize=6.8,weight='bold'); ax.text(61,57,'A1 p2 ← PWM; B1 p18 → S1.2',ha='center',fontsize=5.6); ax.text(61,52,'DIR p1=HIGH; /OE p19=10k pull-up',ha='center',fontsize=5.5); ax.text(61,47,'VCC p20=+5V; GND p10=DGND',ha='center',fontsize=5.5)
 # selector and one output
 ax.add_patch(Rectangle((96,52),22,28,fc='#fffaf1',ec=C['gold'],lw=1.1)); ax.text(107,77,'S1 BBM',ha='center',fontsize=6.8,weight='bold'); ax.text(99,71,'1 ← U1 B1',fontsize=5.5); ax.text(99,66,'2 ← U2 B1',fontsize=5.5); ax.text(99,57,'COM → DOUT0',fontsize=5.5)
 W(ax,80,78,88,78); W(ax,88,78,88,71); W(ax,88,71,96,71); W(ax,80,53,88,53); W(ax,88,53,88,66); W(ax,88,66,96,66)
 W(ax,118,57,122,57); R(ax,122,57,130,57,'R1','33–68Ω'); W(ax,130,57,138,57); lab(ax,138,57,'J2.1 OUT0',C['green'],fs=6.1); W(ax,138,57,138,50); ground(ax,138,50,'J2.2 DGND')
 # enable and direction details
 ax.add_patch(Rectangle((6,42),30,18,fc='#f4f7fa',ec='#9aa6b3',lw=.8)); ax.text(8,57,'CONTROL / RESET STATE',fontsize=6.0,weight='bold'); ax.text(8,53,'Both DIR p1 tied HIGH (A→B).',fontsize=5.4); ax.text(8,49,'/OE p19 active-low; 10k pull-up',fontsize=5.2); ax.text(8,45,'to its VCC; low only after safe init.',fontsize=5.2)
 # Firmware mapping table and limits
 ax.add_patch(Rectangle((6,22),147,16,fc='#f4f7fa',ec='#9aa6b3',lw=.8)); ax.text(8,35,'CURRENT ENF_PWM_BOARD ORDER — NOT A HEADER/PIN-OWNERSHIP APPROVAL',fontsize=6.1,weight='bold',color=C['red']); ax.text(8,31,'0 PA8/TIM1_CH1 • 1 PB14/TIM1_CH2N • 2 PB1/TIM1_CH3N • 3 PB15/TIM12_CH2',fontsize=5.6); ax.text(8,27,'4 PB8/TIM16_CH1 • 5 PB9/TIM17_CH1 • 6 PB7/TIM17_CH1N • 7 PH10/TIM5_CH1 legacy',fontsize=5.6); ax.text(8,23,'Confirm real board header, timer/pin owner, logic polarity and connector grounds before use.',fontsize=5.4)
 textnote(ax,6,8,147,11,'LOGIC OUTPUT ENVELOPE',[
  'Use only for logic loads (design target ≤6mA per line). Exact SN74LVC245A/SN74HCT245 package pinout and decoupling must match the selected manufacturer/package. HCT inputs accept 3.3V logic; never connect buffer outputs together.',
  'This circuit does not drive motors/actuators. The separate fused low-side load switch is on sheet 8 and defaults OFF.'
 ],fs=5.25)
 save(f,'07_Digital_Output_Wired.pdfpage',pdf)

def load_stage(pdf):
 f,ax=sheet('DIO-03 | FUSED LOW-SIDE LOAD SWITCH — TC4427A + IRLZ44N','Disarmed-by-default, external add-on only. LOAD_EN is not assigned to an MCU pin; approve ownership/safety interlock before connecting. Loads stay electrically separate from logic buffers.',8)
 # input / driver area
 ax.add_patch(Rectangle((6,72),20,14,fc='#f6f2fb',ec=C['purple'],lw=1)); ax.text(16,83,'J1 CONTROL',ha='center',fontsize=6.4,weight='bold'); ax.text(16,78,'LOAD_EN future',ha='center',fontsize=5.4); ax.text(16,74,'no MCU pin yet',ha='center',fontsize=5.1)
 W(ax,26,79,31,79); R(ax,31,79,39,79,'R1','100Ω'); W(ax,39,79,44,79); D(ax,44,79); W(ax,44,79,51,79); lab(ax,44,82,'EN_SAFE',C['green'],ha='center',fs=5.4)
 W(ax,44,79,44,71); R(ax,44,71,44,64,'R2','10kΩ',True); ground(ax,44,64,'PGND')
 ax.add_patch(Rectangle((51,65),39,28,fc='#f3f8fc',ec=C['blue'],lw=1.1)); ax.text(70.5,90,'U1 TC4427A • PDIP-8',ha='center',fontsize=6.4,weight='bold'); ax.text(54,85,'p2 IN_A ← EN_SAFE; p3 GND→PGND',fontsize=5.25); ax.text(54,80,'p4 IN_B→PGND; p5 OUT_B open',fontsize=5.25); ax.text(54,75,'p6 VDD→+12V; p7 OUT_A→R3',fontsize=5.25); ax.text(54,70,'p1/p8 NC; C1 100nF + C2 1µF',fontsize=5.15)
 W(ax,90,75,97,75); R(ax,97,75,106,75,'R3','22Ω'); W(ax,106,75,112,75); lab(ax,112,78,'Q1 p1 G',C['red'],ha='center',fs=5.5)
 # VDD feed and bypass note/wire
 W(ax,90,86,97,86); lab(ax,97,88,'+12V',C['blue'],fs=5.5)
 # MOSFET symbol/package block and pins
 ax.add_patch(Rectangle((112,64),30,27,fc='#fffaf1',ec=C['gold'],lw=1.1)); ax.text(127,87,'Q1 IRLZ44N',ha='center',fontsize=6.3,weight='bold'); ax.text(127,83,'TO-220 pin1 = Gate',ha='center',fontsize=5.35); ax.text(127,78,'pin2 = Drain / tab',ha='center',fontsize=5.35); ax.text(127,69,'pin3 = Source',ha='center',fontsize=5.35)
 # Gate-source pulldown and source ground
 W(ax,112,75,108,75); W(ax,108,75,108,68); R(ax,108,68,108,61,'R4','100kΩ',True); W(ax,108,61,108,58); W(ax,108,58,127,58); W(ax,127,58,127,64); lab(ax,108,64,'G-S',C['grey'],ha='right',fs=5.0)
 W(ax,127,64,127,58); ground(ax,127,58,'PGND')
 # low-side drain route from package pin2 to external-load connector
 W(ax,142,78,151,78); W(ax,151,78,151,45); lab(ax,151,75,'Q1 p2 D',C['red'],ha='right',fs=5.3)
 # field load power, series fuse, load and parallel flyback
 ax.add_patch(Rectangle((6,38),147,20,fc='#f3faf6',ec=C['green'],lw=.9)); ax.text(79.5,55,'J2/J3 EXTERNAL LOAD & FUSED SUPPLY',ha='center',fontsize=6.2,weight='bold')
 lab(ax,8,48,'J3.1 +5..24V',C['green'],fs=5.4); ground(ax,20,44,'J3.2 PGND'); W(ax,25,48,31,48); R(ax,31,48,40,48,'F1','≤1A'); W(ax,40,48,48,48); lab(ax,48,48,'LOAD+',C['green'],fs=5.4)
 W(ax,48,48,76,48); ax.add_patch(Rectangle((76,43),30,10,fc='white',ec=C['green'],lw=1,linestyle='--')); ax.text(91,49,'EXTERNAL LOAD',ha='center',fontsize=5.4,weight='bold'); ax.text(91,45,'inductive / resistive',ha='center',fontsize=5.0); W(ax,106,48,151,48); W(ax,151,48,151,45); lab(ax,136,50,'to Q1 drain',C['red'],ha='center',fs=5.2)
 # flyback diode across load, correctly oriented: cathode at +V, anode at drain
 W(ax,76,48,76,54); W(ax,76,54,82,54); ax.add_patch(Rectangle((82,52),18,4,fc='white',ec=C['red'],lw=1)); ax.text(91,54,'D1 SS34',ha='center',va='center',fontsize=5.2,color=C['red']); W(ax,100,54,106,54); W(ax,106,54,106,48)
 # safety note
 textnote(ax,6,8,147,23,'PINOUT / FIRST-POWER-UP SAFETY',[
  'TC4427A pins: 1 NC, 2 IN_A, 3 GND, 4 IN_B, 5 OUT_B, 6 VDD, 7 OUT_A, 8 NC. Tie unused IN_B low; decouple +12V at pins6/3. LOAD_EN defaults OFF via R2; Q1 gate defaults OFF via R4.',
  'IRLZ44N TO-220: pin1 G, pin2 D/tab, pin3 S. D1 SS34 cathode goes to LOAD+ and anode to drain. Use fused current-limited supply and dummy resistive load first; ≤1A prototype limit. Verify VGS/SOA/temperature and independent arming interlock before actuator.',
  'No mains or unknown wiring; this external stage does not imply firmware support or any approved new core-board pin.'
 ],fs=5.35)
 save(f,'08_Digital_Load_Driver_Wired.pdfpage',pdf)

def main():
 p=OUT/'R191_PinLevel_Circuit_Schematics.pdf'
 with PdfPages(p) as pdf:
  dac_internal(pdf); dac_external(pdf); adc_internal(pdf); adc_external(pdf); adc_external_afe(pdf); digital_input(pdf); digital_output(pdf); load_stage(pdf)
 print(p,p.stat().st_size)
if __name__=='__main__': main()
