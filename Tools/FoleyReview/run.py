from pathlib import Path
import subprocess as sp, zipfile, io, re, os, shutil
os.chdir(Path(__file__).resolve().parents[2])
B=Path('Builds/FoleyReview')
B.mkdir(parents=True,exist_ok=True)
if not (B/'Player').exists():shutil.copytree('Builds/OverheatAudioTest',B/'Player')
(B/'frames').mkdir(exist_ok=True)
(B/'audio').mkdir(exist_ok=True)
archive=sp.check_output(['git','archive','--format=zip','90c4af7','Assets/Scripts'])
with zipfile.ZipFile(io.BytesIO(archive)) as z:
 sources = [name for name in z.namelist() if name.endswith('.cs')]
 for name in sources: z.extract(name,B/'src')
S=B/'src/Assets/Scripts'
A=Path('Assets/Scripts')
def change(f,old,new):
 p=S/f
 s=p.read_text(encoding='utf-8-sig')
 assert old in s,(f,old)
 p.write_text(s.replace(old,new),encoding='utf8')
def transplant(f,a,b):
 s=(S/f).read_text(encoding='utf-8-sig')
 t=(A/f).read_text(encoding='utf-8-sig')
 change(f,s[s.index(a):s.index(b,s.index(a))],t[t.index(a):t.index(b,t.index(a))])
# The Mono test player uses the serialized layout of the Overheat preview. Keep all new clip slots runtime-only.
for f in ['Audio/AudioManager.cs','GameFeel/WeaponAudioDirector.cs','Weapon/Presentation/WeaponAudioVoicePool.cs','Weapon/Presentation/WeaponPresentationCueData.cs']:
 shutil.copyfile(A/f,S/f)
for k in 'abilityReady dashOverride playerHurtOverride shieldBlock shieldBreak burnA burnB lowAmmo itemPickup'.split():
 change('Audio/AudioManager.cs','[SerializeField] private AudioClip _'+k,'[System.NonSerialized] public AudioClip _'+k)
change('Audio/AudioManager.cs','private AudioClip _overheatStartOverride','public AudioClip _overheatStartOverride')
change('Audio/AudioManager.cs','    public void PlayEnemySpawn(GameObject enemy)\n    {','    public void PlayEnemySpawn(GameObject enemy)\n    {\n        if (OverheatAudioPreview.Frame >= 0) return;')
change(next(S.rglob('EnemyContactDamage.cs')).relative_to(S),'if (player == null ||','if (OverheatAudioPreview.Frame >= 0 || player == null ||')
for k in ['bool OverrideBasicAudio','AudioClip BasicAttackClip','AudioClip LoopStartClip']:change('Weapon/Presentation/WeaponPresentationCueData.cs','public '+k,'[NonSerialized] public '+k)
change('Audio/AudioManager.cs','        StartMainBgm();','        MusicVolume = 0f;')
change('Audio/AudioManager.cs','        _sfx.PlayOneShot(clip,','        OverheatAudioPreview.Mark(clip);\n        _sfx.PlayOneShot(clip,')
change('Audio/AudioManager.cs','        voice.clip = clip;','        OverheatAudioPreview.Mark(clip);\n        voice.clip = clip;')
change('Weapon/Presentation/WeaponAudioVoicePool.cs','        voice.Source.clip = clip;','        OverheatAudioPreview.Mark(clip);\n        voice.Source.clip = clip;')
change('GameFeel/WeaponAudioDirector.cs','            source.PlayOneShot(cueData.LoopStartClip);','            OverheatAudioPreview.Mark(cueData.LoopStartClip);\n            source.PlayOneShot(cueData.LoopStartClip);')
change('Player/PlayerHealth.cs','TakeDamageInternal(amount, bypassInvulnerability: true);','TakeDamageInternal(amount, bypassInvulnerability: true, burning: true);')
change('Player/PlayerHealth.cs','TakeDamageInternal(int amount, bool bypassInvulnerability)','TakeDamageInternal(int amount, bool bypassInvulnerability, bool burning=false)')
change('Player/PlayerHealth.cs','            _shieldCharges--;','            _shieldCharges--;\n            AudioManager.Instance?.PlayPlayerShieldHit(_shieldCharges==0,burning);')
change('Player/PlayerHealth.cs','        AudioManager.TryPlayPlayerHurt();','        if (burning) AudioManager.Instance?.PlayPlayerBurn(); else AudioManager.TryPlayPlayerHurt();')
transplant('Weapon/Base/WeaponBehaviourBase.cs','    protected bool TrySpendManualAmmo','    // Spawns explosive projectile')
change('Weapon/Managers/WeaponManager.cs','fireInputReady && IsFireHeld()','OverheatAudioPreview.Firing')
change('Weapon/Managers/WeaponManager.cs','fireInputReady && IsFirePressed()','OverheatAudioPreview.Firing')
change('Weapon/Managers/WeaponManager.cs','bool abilityPressed = IsAbilityPressed();','bool abilityPressed = false;')
change('Economy/MaterialPickupReceiver.cs','        _inventory?.AddPickup(type, amount);','        _inventory?.AddPickup(type, amount);\n        AudioManager.Instance?.PlayItemPickup();')
change('Level/WorldPickup.cs','            _pickable.OnPickedUp();','            _pickable.OnPickedUp();\n            AudioManager.Instance?.PlayItemPickup();')
p=S/'Economy/RunStartWeaponChoice.cs'
s=p.read_text(encoding='utf8')
s=s[:s.index('        if (TutorialDirector.IsActive)')]+'''        _weaponManager.ClearEquippedWeapons();
        _weaponManager.AddWeapon(_weaponPool[0]);
        entrance?.CompleteStartup();
    }

'''+s[s.index('    private List<WeaponData> PickTwoRandomWeapons()'):]
p.write_text(s,encoding='utf8')
change('EntranceCinematic.cs',' || !_focused)',' )')
camera=next(S.rglob('ThirdPersonCamera.cs')).relative_to(S)
change(camera,'        Quaternion orbit = Quaternion.Euler(_pitch, _yaw, 0f);','        _yaw=OverheatAudioPreview.Yaw; _pitch=OverheatAudioPreview.Pitch;\n        Quaternion orbit = Quaternion.Euler(_pitch, _yaw, 0f);')
# Bind the actual imported sources and cue table from the working tree.
ids={}
for p in [*Path('Assets/Audio/Foley').glob('*.wav'),*Path('Assets/Audio/PlayerDamage').glob('*.wav'),*Path('Assets/Audio').glob('*manual_wazel.ogg')]:
 g=re.search('guid: (\\w+)',Path(str(p)+'.meta').read_text())[1]
 ids[g]=p.stem
 raw=B/'audio'/(p.stem+'.pcm')
 if not raw.exists() or raw.stat().st_mtime<p.stat().st_mtime:
  sp.run(['ffmpeg','-loglevel','error','-y','-i',str(p),'-ar','48000','-ac','1','-f','s16le',str(raw)],check=True)
(B/'clips.txt').write_text('\n'.join(ids.values()))
rows=[]
for p in Path('Assets/ScriptableObjects/WeaponPresentation').glob('*.asset'):
 for t in p.read_text().split('  - Cue: ')[1:]:
  if 'OverrideBasicAudio: 1' not in t:continue
  names=[ids[k] for k in re.findall(r'(?:BasicAttackClip|LoopStartClip): \{fileID: 8300000, guid: (\w+)',t)]
  rows.append('|'.join([t.splitlines()[0],re.search(r'\n    Volume: (\S+)',t)[1],re.search(r'\n    MinimumDistance: (\S+)',t)[1]]+names))
(B/'routes.txt').write_text('\n'.join(rows))
shutil.copyfile('Tools/FoleyReview/OverheatAudioPreview.cs',B/'OverheatAudioPreview.cs')

M=B/'Player/DumpsterFire-OverheatAudioTest_Data/Managed'
rsp=Path('Library/Bee/artifacts/1900b0aP.dag/Assembly-CSharp.rsp')
if not rsp.exists():
    rsp=max(Path('Library/Bee/artifacts').glob('*.dag/Assembly-CSharp.rsp'), key=lambda f:f.stat().st_mtime)
s=rsp.read_text(encoding='utf-8-sig').splitlines()
args=[a for a in s if not a.startswith(('-out:','-refout:','"Assets/Scripts/'))]
for name in sources:
 p=B/'src'/name
 if 'Editor' in p.parts or p.name=='OverheatAudioPreview.cs':continue
 if p.name=='SaveManager.cs':
  (B/p.name).write_text(p.read_text(encoding='utf8').replace('Path.Combine(Application.persistentDataPath, SaveFileName)','Path.Combine(Directory.GetCurrentDirectory(), SaveFileName)'),encoding='utf8')
  p=B/p.name
 args.append('"'+p.as_posix()+'"')
args+=['"Builds/FoleyReview/OverheatAudioPreview.cs"',f'-out:"{M.as_posix()}/Assembly-CSharp.dll"']
(B/'player.rsp').write_text('\n'.join(args))
compiler=r'C:\Program Files\Unity\Hub\Editor\6000.3.13f1\Editor\Data\DotNetSdkRoslyn\csc.dll'
p=sp.run(['dotnet',compiler,'@Builds/FoleyReview/player.rsp'],capture_output=True)
messages=(p.stdout+p.stderr).decode(errors='replace')
(B/'compiler.txt').write_text(messages,encoding='utf8')
print(p.returncode,'\n'.join(x for x in messages.splitlines() if 'error ' in x)[:1800],flush=True)
if p.returncode:raise SystemExit(1)
f=(B/'Player/DumpsterFire-OverheatAudioTest.exe').resolve()
si=sp.STARTUPINFO();si.dwFlags|=sp.STARTF_USESHOWWINDOW;si.wShowWindow=0
p=sp.Popen([str(f),'-screen-fullscreen','0','-screen-width','1280','-screen-height','720','-force-d3d12','-logFile',str((B/'review.log').resolve()),'-job-worker-count','3'],cwd=B.resolve(),startupinfo=si,creationflags=sp.CREATE_NO_WINDOW)
try:
    result = p.wait(timeout=480)
    if result: raise SystemExit(result)
except sp.TimeoutExpired:p.terminate();raise
log = (B/'review.log').read_text(errors="replace")
if 'FINISHED 960' not in log:
    raise RuntimeError('Captura incompleta. Revisar review.log.')
