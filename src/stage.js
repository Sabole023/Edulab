/* Edulab museum stage: a tiny WebGL viewer for the character packs. No library. Draws only while something moves. */
'use strict';
var Stage=(function(){
var VS='attribute vec3 p,n;attribute vec2 t;attribute vec4 w;uniform mat4 m;uniform vec4 org;uniform vec3 neck,head;uniform vec4 A0,A1;uniform vec4 th;uniform vec3 body;uniform float roll;varying vec2 u,q;varying vec3 N;varying float f;'+
'vec2 ro(vec2 v,float a,float s){float c=cos(a),z=sin(a),o=v.x*s;return vec2((o*c+v.y*z)*s,v.y*c-o*z);}'+
'void main(){u=t;q=p.xy;vec3 P=p,M=n;float s=A1.w;'+
'if(w.y>.5){vec2 S=A0.xy,E=A0.zw,W=A1.xy;if(roll>0.){float ra=roll*w.x,rc=cos(ra),rs=sin(ra);vec2 X=normalize(E-S),Y=vec2(-X.y,X.x)*s;vec3 d=vec3(P.xy-S,P.z-A1.z);float ax=dot(d.xy,X),o=dot(d.xy,Y);P=vec3(S+X*ax+Y*(o*rc-d.z*rs),A1.z+o*rs+d.z*rc);float nx=dot(M.xy,X);o=dot(M.xy,Y);M=vec3(X*nx+Y*(o*rc-M.z*rs),o*rs+M.z*rc);}vec2 e=S+ro(E-S,th.x,s);float a=th.x+w.z*(th.y-th.x);vec2 r=e+ro(P.xy-E,a,s);if(w.w>.002){vec2 k=e+ro(W-E,th.y,s);a=th.y+w.w*(th.z-th.y);r=mix(r,k+ro(P.xy-W,a,s),step(.98,w.z));}P.xy=r;P.z+=th.w*smoothstep(0.,1.,length(p.xy-S)/140.);M.xy=ro(M.xy,a,s);}'+
'else{float k=w.x;vec3 d=P-neck;float a=head.x*k,c=cos(a),z=sin(a);d.xz=vec2(d.x*c+d.z*z,d.z*c-d.x*z);M.xz=vec2(M.x*c+M.z*z,M.z*c-M.x*z);a=head.y*k;c=cos(a);z=sin(a);d.xy=vec2(d.x*c-d.y*z,d.y*c+d.x*z);a=head.z*k;c=cos(a);z=sin(a);d.yz=vec2(d.y*c+d.z*z,d.z*c-d.y*z);P=neck+d;}'+
'float g=(org.y-P.y)/org.w;P.x+=body.x*g*g*org.w;P.z+=body.z*g*g*org.w;float br=body.y;P.y=org.y-(org.y-P.y)*(1.+br);P.x=org.x+(P.x-org.x)*(1.-br*.6);'+
'N=M;f=w.y;gl_Position=m*vec4((P.x-org.x)/org.w,(org.y-P.y)/org.w,(P.z-org.z)/org.w,1.);}';
var FS='precision highp float;uniform sampler2D x;uniform vec4 e0,e1,lt;uniform vec2 tl,lid,ts;uniform mat3 nm;uniform vec3 fx;varying vec2 u,q;varying vec3 N;varying float f;'+
'vec4 eye(vec3 c,vec4 e,float a,float L){if(L<.02)return vec4(c,0.);vec2 d=q-e.xy;float k=cos(a),s=sin(a);d=vec2(d.x*k+d.y*s,d.y*k-d.x*s)/e.zw;float r=length(d/vec2(1.16,1.26));if(r>1.)return vec4(c,0.);'+
'float b=.28+.46*(1.-d.x*d.x),l=mix(-1.3,b,L),o=mix(1.4,l,smoothstep(.55,1.,L));vec3 p=texture2D(x,lt.zw+(q+.5-lt.xy)*ts).rgb;float w=.13*(1.-.55*d.x*d.x);'+
'float cv=max(1.-smoothstep(l-.05,l+.03,d.y),smoothstep(o-.03,o+.05,d.y));vec3 z=mix(c,p,cv);z=mix(z,p*.2,(1.-smoothstep(w*.55,w,abs(d.y-l)))*step(abs(d.x),1.02)*smoothstep(.02,.2,L));return vec4(mix(c,z,1.-smoothstep(.86,1.,r)),1.);}'+
'void main(){vec3 c=texture2D(x,u).rgb;vec3 n=normalize(N);if(f<.5&&N.z>0.){c=eye(c,e0,tl.x,lid.x).rgb;c=eye(c,e1,tl.y,lid.y).rgb;}n=normalize(nm*n);float d=dot(n,normalize(vec3(-.35,.5,.8)));c*=.9+.13*d;c+=fx.x*pow(1.-clamp(n.z,0.,1.),3.)*.1;gl_FragColor=vec4(c*fx.y,1.)*fx.z;}';
var VP='attribute vec3 p;attribute vec4 c;uniform mat4 m;varying vec4 k;void main(){k=c;gl_Position=m*vec4(p,1.);}';
var FP='precision mediump float;varying vec4 k;void main(){gl_FragColor=vec4(k.rgb*k.a,k.a);}';
function mul(a,b){var o=new Float32Array(16),i,j;for(i=0;i<4;i++)for(j=0;j<4;j++)o[i*4+j]=a[j]*b[i*4]+a[4+j]*b[i*4+1]+a[8+j]*b[i*4+2]+a[12+j]*b[i*4+3];return o}
function persp(f,a,n,r){var t=1/Math.tan(f/2);return new Float32Array([t/a,0,0,0,0,t,0,0,0,0,(r+n)/(n-r),-1,0,0,2*r*n/(n-r),0])}
function tr(x,y,z){return new Float32Array([1,0,0,0,0,1,0,0,0,0,1,0,x,y,z,1])}
function rx(a){var c=Math.cos(a),s=Math.sin(a);return new Float32Array([1,0,0,0,0,c,s,0,0,-s,c,0,0,0,0,1])}
function ry(a){var c=Math.cos(a),s=Math.sin(a);return new Float32Array([c,0,-s,0,0,1,0,0,s,0,c,0,0,0,0,1])}
function sc(s){return new Float32Array([s,0,0,0,0,s,0,0,0,0,s,0,0,0,0,1])}
function ease(t){return t<0?0:t>1?1:t*t*(3-2*t)}
function wrap(a){while(a>Math.PI)a-=2*Math.PI;while(a<-Math.PI)a+=2*Math.PI;return a}

async function unpack(buf){
  var dv=new DataView(buf),l=dv.getUint32(0,true),meta=JSON.parse(new TextDecoder().decode(new Uint8Array(buf,4,l))),o=4+l;
  var g=await new Response(new Blob([new Uint8Array(buf,o,meta.geo)]).stream().pipeThrough(new DecompressionStream('gzip'))).arrayBuffer();
  var img=await createImageBitmap(new Blob([new Uint8Array(buf,o+meta.geo)],{type:'image/webp'}));
  var n=meta.nv,a=new Int16Array(g,0,n*3),b=new Uint16Array(g,n*6,n*2),c=new Uint8Array(g,n*10,n*4),ix=new Uint16Array(g.slice(n*14)),i,j;
  var pos=new Float32Array(n*3),uv=new Float32Array(n*2),wt=new Uint8Array(n*4),nr=new Float32Array(n*3);
  for(i=0;i<n;i++){for(j=0;j<3;j++)pos[i*3+j]=a[j*n+i]/16;uv[i*2]=b[i]/65535;uv[i*2+1]=b[n+i]/65535;for(j=0;j<4;j++)wt[i*4+j]=c[j*n+i]}
  for(i=0;i<ix.length;i+=3){var A=ix[i]*3,B=ix[i+1]*3,C=ix[i+2]*3,ux=pos[B]-pos[A],uy=pos[B+1]-pos[A+1],uz=pos[B+2]-pos[A+2],vx=pos[C]-pos[A],vy=pos[C+1]-pos[A+1],vz=pos[C+2]-pos[A+2];
    var x=uy*vz-uz*vy,y=uz*vx-ux*vz,z=ux*vy-uy*vx;[A,B,C].forEach(function(k){nr[k]+=x;nr[k+1]+=y;nr[k+2]+=z})}
  for(i=0;i<n;i++){var q=Math.hypot(nr[i*3],nr[i*3+1],nr[i*3+2])||1;nr[i*3]/=q;nr[i*3+1]/=q;nr[i*3+2]/=q}
  return {meta:meta,pos:pos,uv:uv,wt:wt,nr:nr,ix:ix,img:img}
}

function Stage(cv,opt){
  opt=opt||{};var gl=cv.getContext('webgl',{alpha:true,antialias:true,premultipliedAlpha:true,powerPreference:'low-power',preserveDrawingBuffer:!!opt.keep});if(!gl)throw new Error('webgl');
  var self=this,actors=[],raf=0,last=0,clock=0,view={yaw:0,pitch:.03,dist:3.2,y:.5,x:0,fov:.42},want={yaw:0,pitch:.03,dist:3.2,y:.5,x:0},dead=false,still=!!opt.still,props=null,paused=false,moving=false,ptr={x:0,y:0},hot=-1;
  function sh(t,s){var o=gl.createShader(t);gl.shaderSource(o,s);gl.compileShader(o);if(!gl.getShaderParameter(o,gl.COMPILE_STATUS))throw new Error(gl.getShaderInfoLog(o));return o}
  function prog(v,f){var p=gl.createProgram(),i,o={p:p,u:{},a:{}};gl.attachShader(p,sh(gl.VERTEX_SHADER,v));gl.attachShader(p,sh(gl.FRAGMENT_SHADER,f));gl.linkProgram(p);var n=gl.getProgramParameter(p,gl.ACTIVE_UNIFORMS);for(i=0;i<n;i++){var u=gl.getActiveUniform(p,i).name;o.u[u]=gl.getUniformLocation(p,u)}n=gl.getProgramParameter(p,gl.ACTIVE_ATTRIBUTES);for(i=0;i<n;i++){var a=gl.getActiveAttrib(p,i).name;o.a[a]=gl.getAttribLocation(p,a)}return o}
  var P=prog(VS,FS),L=prog(VP,FP),aniso=gl.getExtension('EXT_texture_filter_anisotropic');
  function buf(t,d){var b=gl.createBuffer();gl.bindBuffer(t,b);gl.bufferData(t,d,gl.STATIC_DRAW);return b}
  function upload(d){var o={meta:d.meta,n:d.ix.length,bp:buf(gl.ARRAY_BUFFER,d.pos),bn:buf(gl.ARRAY_BUFFER,d.nr),bt:buf(gl.ARRAY_BUFFER,d.uv),bw:buf(gl.ARRAY_BUFFER,d.wt),bi:buf(gl.ELEMENT_ARRAY_BUFFER,d.ix),tx:gl.createTexture()};
    gl.bindTexture(gl.TEXTURE_2D,o.tx);gl.pixelStorei(gl.UNPACK_COLORSPACE_CONVERSION_WEBGL,gl.NONE);gl.texImage2D(gl.TEXTURE_2D,0,gl.RGB,gl.RGB,gl.UNSIGNED_BYTE,d.img);d.img.close();
    [[gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE],[gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE],[gl.TEXTURE_MIN_FILTER,gl.LINEAR],[gl.TEXTURE_MAG_FILTER,gl.LINEAR]].forEach(function(p){gl.texParameteri(gl.TEXTURE_2D,p[0],p[1])});
    return o}
  function drop(o){if(!o)return;[o.bp,o.bn,o.bt,o.bw,o.bi].forEach(function(b){gl.deleteBuffer(b)});gl.deleteTexture(o.tx)}
  /* actor: x, z, scale, yaw; act: one-shot motion with its start time */
  this.set=function(i,data,place){var a=actors[i]||(actors[i]={blink:1.5+Math.random()*3,seed:Math.random()*9,act:null,born:0});drop(a.g);a.g=data?upload(data):null;a.x=place&&place.x||0;a.z=place&&place.z||0;a.s=place&&place.s||1;a.yaw=place&&place.yaw||0;a.born=clock;self.kick();return a};
  this.play=function(i,kind){var a=actors[i];if(!a||!a.g)return 0;a.act={k:kind,t:clock};self.kick();return kind=='wave'?3.4:kind=='hi'?2.6:1.3};
  this.canWave=function(i){return !!(actors[i]&&actors[i].g&&actors[i].g.meta.arm)};
  this.look=function(v,now){for(var k in v){want[k]=v[k];if(now)view[k]=v[k]}self.kick()};this.view=want;
  this.point=function(x,y){ptr.x=x;ptr.y=y};this.hot=function(i){if(hot!=i){hot=i;self.kick()}};
  this.still=function(b){still=b;self.kick()};
  this.floor=function(list){if(props){gl.deleteBuffer(props.b)}if(!list||!list.length){props=null;return}props={b:buf(gl.ARRAY_BUFFER,new Float32Array(list)),n:list.length/7};self.kick()};
  function pose(a,dt){
    var m=a.g.meta,t=clock+a.seed,o={head:[0,0,0],body:[0,0,0],th:[0,0,0,0],lid:[0,0],y:0,yaw:0,sq:0},r=still?0:1;
    o.body[1]=r*.0045*Math.sin(t*1.9);o.body[0]=r*.006*Math.sin(t*.8);o.head[1]=r*.022*Math.sin(t*.8+.6);o.head[0]=r*(.05*Math.sin(t*.53)+ptr.x*.16);o.head[2]=r*(.012*Math.sin(t*1.1)+ptr.y*.06);
    var hand=r*.03*Math.sin(t*1.9);
    if(r){a.blink-=dt;if(a.blink<0){var b=-a.blink/.2;if(b>1){a.blink=2.2+Math.random()*3.6}else{o.lid[0]=o.lid[1]=Math.sin(b*Math.PI)}}}
    var U=0,F=0,H=0,up=0,A=m.arm;
    if(a.act){var k=a.act.k,s=clock-a.act.t,d=k=='wave'?3.4:k=='hi'?2.6:1.3;if(s>d)a.act=null;else{
      if(k=='wave'){up=ease(s/.55)*ease((d-s)/.6);var wv=ease((s-.4)/.25)*ease((d-.55-s)/.3);H=Math.sin((s-.4)*9.5)*wv;o.head[1]+=.07*up*(A?A.side:1);o.body[0]+=.012*up*(A?A.side:-1);if(s>1&&s<1.18)o.lid[0]=o.lid[1]=1;
        if(!A){var j=Math.abs(Math.sin(s*5.2))*ease(s/.2)*ease((d-s)/.5);o.y=.045*j;o.body[0]+=.03*Math.sin(s*5.2)*up;o.head[1]+=.06*Math.sin(s*5.2)*up}}
      if(k=='hi'){var bw=ease(s/.5)*(1-ease((s-1.05)/.5));o.head[2]+=.3*bw;o.body[2]+=.13*bw;if(bw>.55)o.lid[0]=o.lid[1]=ease((bw-.55)/.3);var hp=s>1.6&&s<2.2?Math.sin((s-1.6)/.6*Math.PI):0;o.y=.035*hp;o.head[1]+=.1*hp*(A?-A.side:1);if(A)up=.12*bw}
      if(k=='wink'){var wk=ease(s/.13)*ease((d-.45-s)/.18),e=A&&A.side>0?0:1;o.lid[e]=Math.max(o.lid[e],wk);o.lid[1-e]=Math.max(0,o.lid[1-e]*(1-wk));o.head[1]+=(e?.12:-.12)*ease(s/.25)*ease((d-s)/.5);o.head[0]+=(e?-.1:.1)*ease(s/.25)*ease((d-s)/.5);o.body[1]-=.012*wk}
    }}
    if(A){var tu=A.up==null?.95:A.up,tf=A.fore==null?2.72:A.fore,e1=ease(up);
      if(A.roll){var bend=A.ang[0]-A.ang[1];tu=A.up==null?Math.max(.8,Math.min(1.35,2.5-bend)):A.up;o.roll=Math.PI*e1;U=(tu-A.ang[0])*ease(up*1.2);var x=(tf-tu-bend)*e1;F=U+x+H*.3;var G=F+H*.2+(A.hand||0)*e1;o.th=[U+hand*.4,F+hand*.6,G+hand*.7,0]}
      else{var f1=wrap(tf-A.ang[1]),f2=f1+wrap(tf+.05-A.ang[2]-f1);U=wrap(tu-A.ang[0])*ease(up*1.25);F=f1*e1+H*.27;var G=f2*ease(up*.95)+H*.42;o.th=[U+hand*.4,F+hand*.7,G+hand,up*(A.fwd==null?26:A.fwd)]}}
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
    gl.useProgram(P.p);
    actors.forEach(function(a,i){if(!a||!a.g)return;var g=a.g,m=g.meta,o=pose(a,dt),A=m.arm,b=a.born?Math.min(1,(clock-a.born)/.45):1,md=mul(mul(mul(tr(a.x,o.y*a.s,a.z),ry(a.yaw)),sc(a.s)),tr(0,0,0)),mm=mul(cam,md);a.top=a.s;
      gl.uniformMatrix4fv(P.u.m,false,mul(pr,mm));gl.uniformMatrix3fv(P.u.nm,false,new Float32Array([mm[0]/a.s,mm[1]/a.s,mm[2]/a.s,-mm[4]/a.s,-mm[5]/a.s,-mm[6]/a.s,mm[8]/a.s,mm[9]/a.s,mm[10]/a.s]));
      gl.uniform4f(P.u.org,m.cx==null?m.neck[0]:m.cx,m.base,0,m.base);gl.uniform3f(P.u.neck,m.neck[0],m.neck[1],0);gl.uniform3fv(P.u.head,o.head);gl.uniform3fv(P.u.body,o.body);
      if(A){gl.uniform4f(P.u.A0,A.p[0][0],A.p[0][1],A.p[1][0],A.p[1][1]);gl.uniform4f(P.u.A1,A.p[2][0],A.p[2][1],A.z,A.side)}else{gl.uniform4f(P.u.A0,0,0,0,0);gl.uniform4f(P.u.A1,0,0,0,1)}gl.uniform4fv(P.u.th,o.th);gl.uniform1f(P.u.roll,o.roll||0);
      var e=m.eyes;gl.uniform4f(P.u.e0,e[0][0],e[0][1],e[0][2],e[0][3]);gl.uniform4f(P.u.e1,e[1][0],e[1][1],e[1][2],e[1][3]);gl.uniform2f(P.u.tl,e[0][4],e[1][4]);gl.uniform2fv(P.u.lid,o.lid);
      gl.uniform4f(P.u.lt,m.lid[0],m.lid[1],(m.lid[2]*1),(m.lid[3]*1));gl.uniform2f(P.u.ts,m.lid[4],m.lid[5]);gl.uniform3f(P.u.fx,.4,hot==i?1.05:1,ease(b));
      attr(P.a.p,g.bp,3,gl.FLOAT);attr(P.a.n,g.bn,3,gl.FLOAT);attr(P.a.t,g.bt,2,gl.FLOAT);attr(P.a.w,g.bw,4,gl.UNSIGNED_BYTE,true);gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,g.bi);gl.bindTexture(gl.TEXTURE_2D,g.tx);gl.drawElements(gl.TRIANGLES,g.n,gl.UNSIGNED_SHORT,0);if(b<1||a.act)mv+=1});for(var q in P.a)if(P.a[q]>=0)gl.disableVertexAttribArray(P.a[q]);
    moving=mv>.0015;return !still||moving};
  /* screen position (css px) of a point in the world */
  this.project=function(x,y,z){var m=self.pv;if(!m)return null;var X=m[0]*x+m[4]*y+m[8]*z+m[12],Y=m[1]*x+m[5]*y+m[9]*z+m[13],W=m[3]*x+m[7]*y+m[11]*z+m[15];return [(X/W*.5+.5)*cv.clientWidth,(.5-Y/W*.5)*cv.clientHeight]};
  this.actors=actors;
  this.dispose=function(){dead=true;self.pause();actors.forEach(function(a){if(a)drop(a.g)});if(props)gl.deleteBuffer(props.b);var x=gl.getExtension('WEBGL_lose_context');if(x)x.loseContext()};
  document.addEventListener('visibilitychange',function(){if(document.hidden){if(raf)cancelAnimationFrame(raf);raf=0}else{last=performance.now();self.kick()}});
}
Stage.unpack=unpack;return Stage})();
