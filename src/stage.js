/* Edulab museum stage: a tiny WebGL viewer for the character packs. No library. Draws only while something moves. */
'use strict';
var Stage=(function(){
/* rig: head and neck, one arm with shoulder, elbow and wrist, the other arm as a soft bend, hair and cloth that lag behind */
var VS='attribute vec3 p;attribute vec2 t;attribute vec4 w;uniform mat4 m;uniform vec4 org,A0,A1,th;uniform vec3 head,body;uniform vec2 neck,sw;uniform float roll,oa,flip;varying vec2 u,q;'+
'vec2 ro(vec2 v,float a,float s){float c=cos(a),z=sin(a),o=v.x*s;return vec2((o*c+v.y*z)*s,v.y*c-o*z);}'+
'void main(){u=t;q=p.xy;vec3 P=p;float s=A1.w;'+
'if(w.y>.5){vec2 S=A0.xy,E=A0.zw,W=A1.xy;if(roll>0.){float ra=roll*w.x,rc=cos(ra),rs=sin(ra);vec2 X=normalize(E-S),Y=vec2(-X.y,X.x)*s,d=P.xy-S;float o=dot(d,Y);P=vec3(S+X*dot(d,X)+Y*(o*rc-P.z*rs),o*rs+P.z*rc);}else P.z=0.;'+
'vec2 e=S+ro(E-S,th.x,s);float a=th.x+w.z*(th.y-th.x);vec2 r=e+ro(P.xy-E,a,s);if(w.w>.002){vec2 k=e+ro(W-E,th.y,s);a=th.y+w.w*(th.z-th.y);r=mix(r,k+ro(P.xy-W,a,s),step(.98,w.z));}P.xy=r;P.z*=.35;}'+
'else{if(w.z>.002){vec2 S=vec2(2.*neck.x-A0.x,A0.y);P.xy=S+ro(P.xy-S,oa*w.z,-s);}'+
'float k=w.x;vec2 d=P.xy-neck;d.x+=P.z*sin(head.x)*k;d.y+=P.z*sin(head.z)*k;d.x*=1.-.12*abs(sin(head.x))*k;float a=head.y*k;d=vec2(d.x*cos(a)-d.y*sin(a),d.y*cos(a)+d.x*sin(a));d.y+=head.z*k*46.;P.xy=neck+d;P.z=0.;'+
'P.x+=w.w*(sw.x+4.5*sin(sw.y-p.y*.0085));}'+
'float g=(org.y-P.y)/org.w;P.x+=body.x*g*g*org.w;P.y+=body.z*g*g*org.w;P.y=org.y-(org.y-P.y)*(1.+body.y);P.x=org.x+(P.x-org.x)*(1.-body.y*.6)*flip;'+
'gl_Position=m*vec4((P.x-org.x)/org.w,(org.y-P.y)/org.w,P.z/org.w,1.);}';
/* face: lids, gaze, brows and mouth bend the original picture, nothing is redrawn except the closed lid */
var FS='precision highp float;uniform sampler2D x;uniform vec4 e0,e1,lt,mo;uniform vec2 tl,lid,ts,gz,ex;uniform vec3 fx;varying vec2 u,q;'+
'vec2 rt(vec2 d,float a){float k=cos(a),s=sin(a);return vec2(d.x*k+d.y*s,d.y*k-d.x*s);}'+
'vec2 look(vec4 e,float a){vec2 d=rt(q-e.xy,a)/e.zw;float r=dot(d,d);vec2 o=-gz*e.zw*max(0.,1.-r)*step(r,1.);vec2 b=(d-vec2(0.,-1.95))/vec2(1.75,.95);o.y+=ex.x*e.w*exp(-dot(b,b)*1.6);return o;}'+
'vec4 eye(vec4 c,vec4 e,float a,float L){if(L<.02)return c;vec2 d=rt(q-e.xy,a)/e.zw;float r=length(d/vec2(1.16,1.26));if(r>1.)return c;'+
'float b=.28+.46*(1.-d.x*d.x),l=mix(-1.3,b,L),o=mix(1.4,l,smoothstep(.55,1.,L));vec3 p=texture2D(x,lt.zw+(q+.5-lt.xy)*ts).rgb;float w=.13*(1.-.55*d.x*d.x);'+
'float cv=max(1.-smoothstep(l-.05,l+.03,d.y),smoothstep(o-.03,o+.05,d.y));vec3 z=mix(c.rgb,p,cv);z=mix(z,p*.2,(1.-smoothstep(w*.55,w,abs(d.y-l)))*step(abs(d.x),1.02)*smoothstep(.02,.2,L));return vec4(mix(c.rgb,z,1.-smoothstep(.86,1.,r)),c.a);}'+
'void main(){vec2 o=vec2(0.);if(fx.x>.5){o=look(e0,tl.x)+look(e1,tl.y);vec2 d=rt(q-mo.xy,mo.w),n=d/vec2(mo.z*1.7,mo.z*1.15);float f=max(0.,1.-dot(n,n));f*=f;vec2 k=vec2(d.x/(1.+f*fx.z),d.y/(1.+f*ex.y));o+=rt(k-d,-mo.w);}'+
'vec4 c=texture2D(x,u+o*ts);if(fx.x>.5){c=eye(c,e0,tl.x,lid.x);c=eye(c,e1,tl.y,lid.y);}gl_FragColor=c*fx.y;}';
var VP='attribute vec3 p;attribute vec4 c;uniform mat4 m;varying vec4 k;void main(){k=c;gl_Position=m*vec4(p,1.);}';
var FP='precision mediump float;varying vec4 k;void main(){gl_FragColor=vec4(k.rgb*k.a,k.a);}';
function mul(a,b){var o=new Float32Array(16),i,j;for(i=0;i<4;i++)for(j=0;j<4;j++)o[i*4+j]=a[j]*b[i*4]+a[4+j]*b[i*4+1]+a[8+j]*b[i*4+2]+a[12+j]*b[i*4+3];return o}
function persp(f,a,n,r){var t=1/Math.tan(f/2);return new Float32Array([t/a,0,0,0,0,t,0,0,0,0,(r+n)/(n-r),-1,0,0,2*r*n/(n-r),0])}
function tr(x,y,z){return new Float32Array([1,0,0,0,0,1,0,0,0,0,1,0,x,y,z,1])}
function rx(a){var c=Math.cos(a),s=Math.sin(a);return new Float32Array([1,0,0,0,0,c,s,0,0,-s,c,0,0,0,0,1])}
function ry(a){var c=Math.cos(a),s=Math.sin(a);return new Float32Array([c,0,-s,0,0,1,0,0,s,0,c,0,0,0,0,1])}
function sc(s){return new Float32Array([s,0,0,0,0,s,0,0,0,0,s,0,0,0,0,1])}
function ease(t){return t<0?0:t>1?1:t*t*(3-2*t)}
var DUR={wave:3.4,hi:2.9,wink:1.4};
function wrap(a){while(a>Math.PI)a-=2*Math.PI;while(a<-Math.PI)a+=2*Math.PI;return a}

async function unpack(buf){
  var dv=new DataView(buf),l=dv.getUint32(0,true),meta=JSON.parse(new TextDecoder().decode(new Uint8Array(buf,4,l))),o=4+l;
  var g=await new Response(new Blob([new Uint8Array(buf,o,meta.geo)]).stream().pipeThrough(new DecompressionStream('gzip'))).arrayBuffer();
  var img=await createImageBitmap(new Blob([new Uint8Array(buf,o+meta.geo)],{type:'image/webp'}),{premultiplyAlpha:'premultiply'});
  var n=meta.nv,a=new Int16Array(g,0,n*3),b=new Uint16Array(g,n*6,n*2),c=new Uint8Array(g,n*10,n*4),ix=new Uint16Array(g.slice(n*14)),i,j;
  var pos=new Float32Array(n*3),uv=new Float32Array(n*2),wt=new Uint8Array(n*4);
  for(i=0;i<n;i++){for(j=0;j<3;j++)pos[i*3+j]=a[j*n+i]/16;uv[i*2]=b[i]/65535;uv[i*2+1]=b[n+i]/65535;for(j=0;j<4;j++)wt[i*4+j]=c[j*n+i]}
  return {meta:meta,pos:pos,uv:uv,wt:wt,ix:ix,img:img}
}

function Stage(cv,opt){
  opt=opt||{};var gl=cv.getContext('webgl',{alpha:true,antialias:true,premultipliedAlpha:true,powerPreference:'low-power',preserveDrawingBuffer:!!opt.keep});if(!gl)throw new Error('webgl');
  var self=this,actors=[],raf=0,last=0,clock=0,view={yaw:0,pitch:.03,dist:3.2,y:.5,x:0,fov:.42},want={yaw:0,pitch:.03,dist:3.2,y:.5,x:0},dead=false,still=!!opt.still,props=null,paused=false,moving=false,ptr={x:0,y:0},hot=-1;
  function sh(t,s){var o=gl.createShader(t);gl.shaderSource(o,s);gl.compileShader(o);if(!gl.getShaderParameter(o,gl.COMPILE_STATUS))throw new Error(gl.getShaderInfoLog(o));return o}
  function prog(v,f){var p=gl.createProgram(),i,o={p:p,u:{},a:{}};gl.attachShader(p,sh(gl.VERTEX_SHADER,v));gl.attachShader(p,sh(gl.FRAGMENT_SHADER,f));gl.linkProgram(p);var n=gl.getProgramParameter(p,gl.ACTIVE_UNIFORMS);for(i=0;i<n;i++){var u=gl.getActiveUniform(p,i).name;o.u[u]=gl.getUniformLocation(p,u)}n=gl.getProgramParameter(p,gl.ACTIVE_ATTRIBUTES);for(i=0;i<n;i++){var a=gl.getActiveAttrib(p,i).name;o.a[a]=gl.getAttribLocation(p,a)}return o}
  var P=prog(VS,FS),L=prog(VP,FP),aniso=gl.getExtension('EXT_texture_filter_anisotropic');
  function buf(t,d){var b=gl.createBuffer();gl.bindBuffer(t,b);gl.bufferData(t,d,gl.STATIC_DRAW);return b}
  function upload(d){var o={meta:d.meta,n:d.ix.length,bp:buf(gl.ARRAY_BUFFER,d.pos),bt:buf(gl.ARRAY_BUFFER,d.uv),bw:buf(gl.ARRAY_BUFFER,d.wt),bi:buf(gl.ELEMENT_ARRAY_BUFFER,d.ix),tx:gl.createTexture()};
    gl.bindTexture(gl.TEXTURE_2D,o.tx);gl.pixelStorei(gl.UNPACK_COLORSPACE_CONVERSION_WEBGL,gl.NONE);gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,d.img);d.img.close();
    [[gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE],[gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE],[gl.TEXTURE_MIN_FILTER,gl.LINEAR],[gl.TEXTURE_MAG_FILTER,gl.LINEAR]].forEach(function(p){gl.texParameteri(gl.TEXTURE_2D,p[0],p[1])});
    return o}
  function drop(o){if(!o)return;[o.bp,o.bt,o.bw,o.bi].forEach(function(b){gl.deleteBuffer(b)});gl.deleteTexture(o.tx)}
  /* actor: x, z, scale, yaw; act: one-shot motion with its start time */
  this.set=function(i,data,place){var a=actors[i]||(actors[i]={blink:1.5+Math.random()*3,seed:Math.random()*9,act:null,born:0});drop(a.g);a.g=data?upload(data):null;a.x=place&&place.x||0;a.z=place&&place.z||0;a.s=place&&place.s||1;a.yaw=place&&place.yaw||0;a.born=clock;a.side=a.to=0;a.turn=null;a.act=null;a.lx=null;self.kick();return a};
  this.play=function(i,kind){var a=actors[i];if(!a||!a.g)return 0;a.act={k:kind,t:clock};if(a.side)self.side(i,0);self.kick();return DUR[kind]};
  this.side=function(i,v){var a=actors[i];if(!a||!a.g||(v&&!a.g.meta.back)||a.to==v)return;a.to=v;a.turn=clock;self.kick()};
  this.canWave=function(i){return !!(actors[i]&&actors[i].g&&actors[i].g.meta.arm)};
  this.look=function(v,now){for(var k in v){want[k]=v[k];if(now)view[k]=v[k]}self.kick()};this.view=want;
  this.point=function(x,y){ptr.x=x;ptr.y=y};this.hot=function(i){if(hot!=i){hot=i;self.kick()}};
  this.still=function(b){still=b;self.kick()};
  this.floor=function(list){if(props){gl.deleteBuffer(props.b)}if(!list||!list.length){props=null;return}props={b:buf(gl.ARRAY_BUFFER,new Float32Array(list)),n:list.length/7};self.kick()};
  function pose(a,dt){
    var m=a.g.meta,t=clock+a.seed,o={head:[0,0,0],body:[0,0,0],th:[0,0,0,0],lid:[0,0],gz:[0,0],brow:0,talk:0,smile:0,y:0,oa:0,roll:0},r=still?0:1,A=m.arm,sd=A?A.side:1;
    o.body[1]=r*.005*Math.sin(t*1.9);o.body[0]=r*.007*Math.sin(t*.8);o.head[1]=r*.026*Math.sin(t*.8+.6);o.head[0]=r*(.05*Math.sin(t*.53)+ptr.x*.15);o.head[2]=r*(.03*Math.sin(t*1.9-.5)+ptr.y*.05);o.oa=r*.028*Math.sin(t*1.9+.4);
    var hand=r*.035*Math.sin(t*1.9);
    if(r){a.blink-=dt;if(a.blink<0){var b=-a.blink/.2;if(b>1){a.blink=2.2+Math.random()*3.6}else{o.lid[0]=o.lid[1]=Math.sin(b*Math.PI)}}
      a.gt=(a.gt||0)-dt;if(a.gt<=0){a.gt=1.2+Math.random()*2.6;a.gx=Math.random()<.45?0:(Math.random()-.5)*.36;a.gy=Math.random()<.6?0:(Math.random()-.5)*.16}var ez=dt?1-Math.exp(-dt*16):1,wx=Math.max(-.34,Math.min(.34,ptr.x*.4+(a.gx||0))),wy=Math.max(-.2,Math.min(.2,ptr.y*.22+(a.gy||0)));a.ex=(a.ex||0)+(wx-(a.ex||0))*ez;a.ey=(a.ey||0)+(wy-(a.ey||0))*ez;o.gz=[a.ex,a.ey]}
    var U=0,F=0,H=0,up=0;o.up=0;
    if(a.act){var k=a.act.k,s=clock-a.act.t,d=DUR[k];if(s>d)a.act=null;else{
      if(k=='wave'){up=ease(s/.55)*ease((d-s)/.6);var wv=ease((s-.4)/.25)*ease((d-.55-s)/.3);H=Math.sin((s-.4)*9.5)*wv;o.head[1]+=.075*up*sd;o.body[0]-=.014*up*sd;o.brow=.55*up;o.smile=.12*up;o.gz=[0,0];if(s>1&&s<1.18)o.lid[0]=o.lid[1]=1;o.y=.012*Math.abs(Math.sin((s-.4)*4.75))*wv;
        if(!A){var j=Math.abs(Math.sin(s*5.2))*ease(s/.2)*ease((d-s)/.5);o.y=.05*j;o.body[0]+=.03*Math.sin(s*5.2)*up;o.head[1]+=.07*Math.sin(s*5.2)*up;o.body[1]+=.02*(j-.5)*up}}
      if(k=='hi'){var bw=ease(s/.4)*(1-ease((s-.85)/.45));o.head[2]+=.42*bw;o.body[2]+=.02*bw;o.body[1]-=.012*bw;if(bw>.5)o.lid[0]=o.lid[1]=ease((bw-.5)/.3);var hp=s>1.3&&s<1.8?Math.sin((s-1.3)/.5*Math.PI):0;o.y=.03*hp;o.body[1]+=.012*hp;o.head[1]-=.07*ease((s-1.2)/.3)*ease((d-s)/.5)*sd;o.brow=.5*ease((s-1.2)/.25)*ease((d-s)/.5);var tk=ease((s-1.25)/.15)*ease((d-.35-s)/.2);o.talk=tk*(.06+.3*Math.abs(Math.sin(s*11.5))*(.6+.4*Math.sin(s*5.1)));o.gz=[0,0]}
      if(k=='wink'){var wk=ease(s/.13)*ease((d-.5-s)/.18),e=A&&A.side>0?0:1,g=ease(s/.25)*ease((d-s)/.45);o.lid[e]=Math.max(o.lid[e],wk);o.lid[1-e]=Math.max(0,o.lid[1-e]*(1-wk));o.head[1]+=(e?.12:-.12)*g;o.head[0]+=(e?-.12:.12)*g;o.body[1]-=.012*wk;o.brow=-.18*g;o.smile=.2*g;o.gz=[0,0]}
    }}
    if(A){var tu=A.up==null?.95:A.up,tf=A.fore==null?2.72:A.fore,e1=ease(up);
      if(A.roll){o.roll=Math.PI*ease(up*1.05);F=(2.62-(2*A.ang[0]-A.ang[1]))*ease((up-.15)/.85)+H*.3;var G=F+H*.22;o.th=[0,F+hand*.6*(1-up),G+hand*.8*(1-up),0]}
      else{var f1=wrap(tf-A.ang[1]),f2=f1+wrap(tf+.05-A.ang[2]-f1);U=wrap(tu-A.ang[0])*ease(up*1.25);F=f1*e1+H*.27;var G=f2*ease(up*.95)+H*.42;o.th=[U+hand*.4,F+hand*.7,G+hand,0]}}
    o.up=up;
    /* hair and cloth trail behind whatever the body does */
    var px=(o.body[0]*1.6+o.head[1]*.35)*m.base-o.y*m.base*.25;a.lx=a.lx==null||!dt?px:a.lx+(px-a.lx)*(1-Math.exp(-dt*5.5));o.sw=[r*Math.max(-26,Math.min(26,(a.lx-px)*.9)),r*t*1.7];
    if(a.turn!=null){var q=(clock-a.turn)/.42;if(q>=1){a.turn=null;a.side=a.to;o.flip=1}else{if(q>=.5&&a.side!=a.to)a.side=a.to;o.flip=Math.max(.02,Math.abs(Math.cos(q*Math.PI)))}}else o.flip=1;
    return o}
  function attr(l,b,n,t,norm){if(l==null||l<0)return;gl.bindBuffer(gl.ARRAY_BUFFER,b);gl.enableVertexAttribArray(l);gl.vertexAttribPointer(l,n,t,!!norm,0,0)}
  function frame(ts){
    raf=0;if(dead||paused)return;var calm=!moving&&!self.fast&&ts-last<30;if(calm){raf=requestAnimationFrame(frame);return}var dt=Math.min(.05,(ts-last)/1000||0);last=ts;clock+=dt;var m=self.draw(dt);if(self.after)self.after(dt);if(m)self.kick()}
  this.kick=function(){if(!raf&&!dead&&!paused&&!document.hidden){raf=requestAnimationFrame(frame)}};
  this.pause=function(b){paused=b!==0;if(raf)cancelAnimationFrame(raf);raf=0};
  this.tick=function(t){clock=t;return self.draw(0)};
  this.resume=function(){paused=false;last=performance.now();self.kick()};
  this.frames=0;
  this.draw=function(dt){
    var w=cv.clientWidth,h=cv.clientHeight,d=Math.min(window.devicePixelRatio||1,opt.dpr||1.75);if(!w||!h)return false;var W=Math.round(w*d),H=Math.round(h*d);if(cv.width!=W||cv.height!=H){cv.width=W;cv.height=H}
    self.frames++;var k=dt?1-Math.exp(-dt*9):1,mv=0;for(var i in want){var df=want[i]-view[i];view[i]+=df*k;mv+=Math.abs(df)}
    gl.viewport(0,0,W,H);gl.clearColor(0,0,0,0);gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);gl.enable(gl.DEPTH_TEST);gl.enable(gl.BLEND);gl.blendFunc(gl.ONE,gl.ONE_MINUS_SRC_ALPHA);
    var pr=persp(view.fov,W/H,.1,40),cam=mul(mul(mul(tr(-view.x,0,-view.dist),rx(view.pitch)),ry(view.yaw)),tr(0,-view.y,0)),pv=mul(pr,cam);self.pv=pv;
    if(props){gl.useProgram(L.p);gl.uniformMatrix4fv(L.u.m,false,pv);gl.bindBuffer(gl.ARRAY_BUFFER,props.b);gl.enableVertexAttribArray(L.a.p);gl.enableVertexAttribArray(L.a.c);gl.vertexAttribPointer(L.a.p,3,gl.FLOAT,false,28,0);gl.vertexAttribPointer(L.a.c,4,gl.FLOAT,false,28,12);gl.drawArrays(gl.TRIANGLES,0,props.n);gl.disableVertexAttribArray(L.a.p);gl.disableVertexAttribArray(L.a.c)}
    gl.useProgram(P.p);gl.disable(gl.DEPTH_TEST);
    actors.forEach(function(a,i){if(!a||!a.g)return;var g=a.g,m=g.meta,o=pose(a,dt),A=m.arm,b=a.born?Math.min(1,(clock-a.born)/.3):1,md=mul(tr(a.x,o.y*a.s,a.z),sc(a.s)),e=m.eyes,op=ease(b);
      gl.uniformMatrix4fv(P.u.m,false,mul(pv,md));gl.uniform4f(P.u.org,m.neck[0],m.base,0,m.base);gl.uniform2f(P.u.neck,m.neck[0],m.neck[1]);gl.uniform3fv(P.u.head,o.head);gl.uniform3fv(P.u.body,o.body);gl.uniform2fv(P.u.sw,o.sw);gl.uniform1f(P.u.oa,o.oa);gl.uniform1f(P.u.flip,o.flip);gl.uniform1f(P.u.roll,o.roll);
      if(A){gl.uniform4f(P.u.A0,A.p[0][0],A.p[0][1],A.p[1][0],A.p[1][1]);gl.uniform4f(P.u.A1,A.p[2][0],A.p[2][1],0,A.side)}else{gl.uniform4f(P.u.A0,0,0,0,0);gl.uniform4f(P.u.A1,0,0,0,1)}gl.uniform4fv(P.u.th,o.th);
      gl.uniform4f(P.u.e0,e[0][0],e[0][1],e[0][2],e[0][3]);gl.uniform4f(P.u.e1,e[1][0],e[1][1],e[1][2],e[1][3]);gl.uniform2f(P.u.tl,e[0][4],e[1][4]);gl.uniform2fv(P.u.lid,o.lid);gl.uniform2fv(P.u.gz,o.gz);gl.uniform2f(P.u.ex,o.brow,o.talk);gl.uniform4f(P.u.mo,m.mouth[0],m.mouth[1],m.mouth[2],m.mouth[3]);
      gl.uniform4f(P.u.lt,m.lid[0],m.lid[1],m.lid[2],m.lid[3]);gl.uniform2f(P.u.ts,m.lid[4],m.lid[5]);
      attr(P.a.p,g.bp,3,gl.FLOAT);attr(P.a.t,g.bt,2,gl.FLOAT);attr(P.a.w,g.bw,4,gl.UNSIGNED_BYTE,true);gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,g.bi);gl.bindTexture(gl.TEXTURE_2D,g.tx);
      m.parts.forEach(function(q){if((q[0]=='back')!=!!a.side||(q[0]=='patch'&&o.up<.01))return;gl.uniform3f(P.u.fx,q[0]=='body'?1:0,q[0]=='patch'?op*ease(o.up*5):op,o.smile);gl.drawElements(gl.TRIANGLES,q[2],gl.UNSIGNED_SHORT,q[1]*2)});
      if(b<1||a.act||a.turn!=null)mv+=1});for(var q in P.a)if(P.a[q]>=0)gl.disableVertexAttribArray(P.a[q]);
    moving=mv>.0015;return !still||moving};
  /* screen position (css px) of a point in the world */
  this.project=function(x,y,z){var m=self.pv;if(!m)return null;var X=m[0]*x+m[4]*y+m[8]*z+m[12],Y=m[1]*x+m[5]*y+m[9]*z+m[13],W=m[3]*x+m[7]*y+m[11]*z+m[15];return [(X/W*.5+.5)*cv.clientWidth,(.5-Y/W*.5)*cv.clientHeight]};
  this.actors=actors;
  this.dispose=function(){dead=true;self.pause();actors.forEach(function(a){if(a)drop(a.g)});if(props)gl.deleteBuffer(props.b);var x=gl.getExtension('WEBGL_lose_context');if(x)x.loseContext()};
  document.addEventListener('visibilitychange',function(){if(document.hidden){if(raf)cancelAnimationFrame(raf);raf=0}else{last=performance.now();self.kick()}});
}
Stage.unpack=unpack;return Stage})();
