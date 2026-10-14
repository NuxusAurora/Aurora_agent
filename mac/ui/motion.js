'use strict';
// A single forward-only clock owns typing, thinking and click settlement.
class AuroraMotion {
  constructor(){this.angle=0;this.velocity=0;this.target=null;this.busy=false;this.lastTyping=-Infinity;this.period=120;this.clickAngle=0;this.clickTarget=null;this.clickStart=0;this.clickElapsed=0;}
  type(now){this.lastTyping=now;this.target=null;this.velocity=Math.min(520,Math.max(180,this.velocity+80));}
  state(busy,pro){this.period=pro?60:120;if(this.busy&&!busy)this.settle();this.busy=busy;}
  settle(){this.target=Math.ceil((this.angle+.0001)/this.period)*this.period;this.velocity=Math.max(80,this.velocity);}
  turn(){this.clickStart=this.clickAngle;this.clickTarget=Math.ceil(this.clickAngle/360)*360+360;this.clickElapsed=0;}
  step(now,dt){dt=Math.max(0,Math.min(.05,dt));
    if(this.clickTarget!==null){this.clickElapsed+=dt;const u=Math.min(1,this.clickElapsed/.72);this.clickAngle=this.clickStart+(this.clickTarget-this.clickStart)*(u*u*(3-2*u));if(u===1)this.clickTarget=null;}
    if(this.busy){this.target=null;this.velocity+=(150-this.velocity)*Math.min(1,dt*8);}
    else if(now-this.lastTyping>220&&this.target===null&&this.velocity>0)this.settle();
    if(this.target!==null){const remaining=this.target-this.angle;if(remaining<=.05){this.angle=this.target;this.target=null;this.velocity=0;}else{const speed=Math.max(35,Math.min(this.velocity,remaining*5));this.angle+=Math.min(remaining,speed*dt);}}
    else this.angle+=this.velocity*dt;
    return this.angle;
  }
}
if(typeof module!=='undefined')module.exports={AuroraMotion};else window.AuroraMotion=AuroraMotion;
