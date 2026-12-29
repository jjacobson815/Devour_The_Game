// Run one fresh page per game. The seed drives choices independently of game RNG.
window.play = ({level,seed}) => {
  const actions=[], faults=new Set(), log=a=>{actions.push(i+':'+a);if(actions.length>18)actions.shift()};
  let i=0,r=seed;
  const random=()=>((r=Math.imul(1664525,r)+1013904223>>>0)/4294967296);
  Math.random=random; window.AudioContext=window.webkitAudioContext=undefined;
  let s,p,drive,bar,hold=0,previousLap,leaveAt,stamp=0;
  const admitted=new WeakSet(), stuck=new Map(), input=N.input;
  const key=type=>dispatchEvent(new KeyboardEvent(type,{code:'ArrowLeft'}));
  function reset() {
    const old=s;
    N.restartGame(false,level);
    s=N.s;p=s.player;drive=steer(s);
    if (s===old || p===old?.player || s.objects===old?.objects || s.level!==level ||
        s.timeElapsed || s.eatenCount || p.tier!==1 || p.mass || s.power || s.used?.length ||
        input.targetWorld || input.pointerDown || s.far?.lap || s.status!=='playing' ||
        JSON.stringify(s.bank)!==JSON.stringify(s.brought)) faults.add('dirty restart');
    // Model arriving with a kept power, without modifying food, positions or timers.
    s.bank.horizon=1;
    bar=0;stuck.clear();hold=0;stamp=i;
  }
  function pointer(pointerType) {
    const e={pointerType,pointerId:1,clientX:innerWidth*random(),clientY:innerHeight*random(),bubbles:true};
    for(const type of ['pointerdown','pointerup']) N.canvas.dispatchEvent(new PointerEvent(type,e));
  }
  function rotate(w,h) {
    for(const [k,value] of Object.entries({innerWidth:w,innerHeight:h}))
      Object.defineProperty(window,k,{value,configurable:true});
    dispatchEvent(new Event('resize'));
  }
  function check() {
    const now=parseFloat(N.growthBarEl.style.width);
    if (!Number.isFinite(now) || now<bar && p.tier===tier && s.bumps===bumps)
      faults.add('bar '+p.tier+' '+(s.far?.phase||s.boss.state)+' '+(s.power?.key||'off')+' '+bar+'>'+now);
    bar=now;
    for(const o of s.objects) {
      if (!Number.isFinite(o.x+o.y) || !Number.isFinite(o.mass+o.radius+o.tier))
        throw Error('nonfinite '+o.kind);
      if(o.net && s.power?.key==='horizon' && o.tier>p.tier) admitted.add(o);
      if(o.state==='idle' && Math.abs(o.x-p.x)+Math.abs(o.y-p.y)<.001) {
        if(!stuck.has(o)) stuck.set(o,{i,x:p.x,y:p.y});
        const start=stuck.get(o);
        if(i-start.i>=30 && Math.hypot(p.x-start.x,p.y-start.y)>20)
          faults.add(admitted.has(o) && !s.power ? 'net retained after horizon' : 'attached '+o.kind+' '+(o.net?'net':'free')+' tier '+o.tier+'/'+p.tier);
      } else if(stuck.size) stuck.delete(o);
    }
    if(!Number.isFinite(p.x+p.y+p.mass+p.radius+p.tier+p.targetRadius+s.boss.x+s.boss.y))
      throw Error('nonfinite player or boss');
  }
  let tier,bumps;
  try {
    reset();
    const restart=60+Math.floor(random()*90);
    const power=120+Math.floor(random()*1200);
    const events=['reverse','idle','touch','key','mouse','rotate','pause','reverse','rotate'];
    let next=240;
    // Tide's own pilot allows 420 seconds. Allow another 180 for diversions
    // and recovery. Early out after 120 seconds without food or a phase change.
    let progress='';
    for(i=1;i<=18000 && s.status==='playing';i++) {
      if(i===restart){log('restart');reset()}
      if(i===power){N.usePower(s,'horizon');log('power '+p.tier)}
      if(i===next && events.length) {
        const a=events.shift();log(a);next+=85+Math.floor(random()*95);
        hold=i+10+Math.floor(random()*30);
        if(a==='reverse') players.go(p.x-p.vx*3,p.y-p.vy*3);
        if(a==='idle') input.targetWorld=null;
        if(a==='touch'||a==='mouse')pointer(a);
        if(a==='key')key('keydown');
        if(a==='rotate'){if(innerWidth>innerHeight)rotate(390,844);else rotate(844,390);hold=i}
        if(a==='pause'){
          const before=s.timeElapsed;
          dispatchEvent(new Event('blur'));dispatchEvent(new Event('focus'));
          if(s.timeElapsed!==before)faults.add('pause advanced');
          hold=i;
        }
      }
      const lap=s.far?.lap;
      if(lap && lap!==previousLap) {
        log('join '+p.tier);previousLap=lap;
        leaveAt=random()<.42?i+10+Math.floor(random()*25):-1;
      }
      if(lap && i===leaveAt) {log('leave');players.go(lap.R.x,lap.R.y);hold=i+15}
      if(i>=hold) {
        if(input.keys.size)key('keyup');
        drive(s,i);
      }
      tier=p.tier;bumps=s.bumps;
      N.update(1/30);
      check();
      const mark=[s.eatenCount,p.tier,s.boss.state,s.far?.phase].join('/');
      if(mark!==progress){stamp=i;progress=mark}
      if(i-stamp>3600)break;
    }
    if(s.status!=='won')faults.add('no win '+p.tier+' '+(s.far?.phase||s.boss.state));
  } catch(e) {faults.add('script '+e.stack)}
  return {steps:i-1,status:s?.status,faults:[...faults],actions};
};
