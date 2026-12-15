import { useCallback, useEffect, useRef, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { GlassButton } from './vendor/liquid-glass/glass-button';
import { GlassCard } from './vendor/liquid-glass/glass-card';
import { GlassInput } from './vendor/liquid-glass/glass-input';
import { GlassStyles } from './vendor/liquid-glass/glass-layer';
import { RangeSlider } from './vendor/liquid-glass/controls/RangeSlider';

const host = window.chrome.webview;
const send = (action, fields = {}) => host.postMessage({action, ...fields});
const clearCard = {tint: .35, blur: 5};
const field = {className: 'field-glass', inputClassName: 'text-entry', clearable: false};
const blank = {id: '', site: '', login: '', password: ''};

function App() {
  const [view, setView] = useState('generator');
  const [length, setLength] = useState(16);
  const [key, setKey] = useState('');
  const [status, setStatus] = useState('');
  const [busy, setBusy] = useState(false);
  const [entries, setEntries] = useState([]);
  const [selected, setSelected] = useState('');
  const [editing, setEditing] = useState(blank);
  const [confirm, setConfirm] = useState(false);
  const record = entries.find(entry => entry.Id === selected);
  const requested = useRef(0);
  const lengthRef = useRef(16);
  const generate = useCallback((value) => {
    send('generate', {length: value, revision: ++requested.current});
  }, []);
  useEffect(() => {
    const receive = ({data}) => {
      switch (data.kind) {
        case 'password': if (data.revision === requested.current) setKey(data.value); break;
        case 'status': setStatus(data.value); break;
        case 'busy': setBusy(data.value); break;
        case 'vault':
          setEntries(data.entries);
          setSelected(previous => data.entries.some(item => item.Id === previous) ? previous : data.entries[0]?.Id ?? '');
          setEditing(blank);
          setView('vault');
          setConfirm(false);
          break;
        case 'edit':
          setEditing({id: data.id, site: data.site, login: data.login, password: data.password});
          setView('edit');
          break;
        case 'generator':
          setEntries([]);
          setEditing(blank);
          setView('generator');
          break;
      }
    };
    host.addEventListener('message', receive);

    return () => host.removeEventListener('message', receive);
  }, [generate]);

  function updateLength(value) {
    const next = Math.min(64, Math.max(6, Math.round(value)));
    if (!Number.isFinite(next) || next === lengthRef.current) return;
    lengthRef.current = next;
    requested.current += 1;
    setLength(next);
    setKey('');
  }

  useEffect(() => {
    const timer = setTimeout(() => generate(length), requested.current === 0 ? 0 : 130);
    return () => clearTimeout(timer);
  }, [generate, length]);

  const back = () => { setEditing(blank); setConfirm(false); send('back'); };
  const save = event => {
    event.preventDefault();
    const {id, ...fields} = editing;
    send('save', fields);
  };
  const heading = view === 'vault' ? 'Мои пароли' :
    view === 'edit' ? (editing.id ? 'Изменить запись' : 'Сохранить пароль') : 'Генератор паролей';

  return <>
    <GlassStyles/>
    <div className="scene" aria-hidden="true"><i/><i/><i/></div>
    <main>
      <div className="heading">
        <h1>{heading}</h1>
        {view === 'generator' ? <GlassButton disabled={busy} onClick={() => send('unlock')}>Мои пароли ↗</GlassButton>
          : <GlassButton onClick={back}>← Назад</GlassButton>}
      </div>
      {view === 'generator' && <div className="generator">
        <GlassCard className="panel password-panel" {...clearCard}>
          <div className="panel-label"><span>ПАРОЛЬ</span><span>{length} СИМВ.</span></div>
          <output className="secret" aria-label="Пароль">{key}</output>
          <div className="actions">
            <GlassButton disabled={!key} onClick={() => send('copyPassword')}>Копировать</GlassButton>
            <GlassButton disabled={!key || busy} onClick={() => send('newFromKey')}>Сохранить</GlassButton>
          </div>
        </GlassCard>
        <GlassCard className="panel controls" {...clearCard}>
          <div className="panel-label">ДЛИНА ПАРОЛЯ</div>
          <div className="range">
            <strong>{length}</strong>
            <RangeSlider label="Длина пароля" min={6} max={64} step={1} color="#353535" size="sm" startIcon="none" endIcon="none" showValue={false} restFrost={.55} lensScale={.72} motionSmoothing={48} motionStretch={1} dispersion={0} value={length} onChange={updateLength}/>
          </div>
          <GlassButton className="main-action bg-[#303030] text-white" material="tinted" onClick={() => generate(length)}>Сгенерировать ↻</GlassButton>
        </GlassCard>
      </div>}
      {view === 'vault' && <GlassCard className="panel vault-panel" {...clearCard}>
        <div className="actions"><GlassButton onClick={() => send('newEntry')}>Добавить запись</GlassButton></div>
        <div className="records" role="group" aria-label="Сохранённые записи">
          {entries.length ? entries.map(entry =>
            <GlassButton key={entry.Id} className="record" aria-pressed={selected === entry.Id}
              onClick={() => {setSelected(entry.Id); setConfirm(false);}}>
              {entry.Site}{entry.Login ? ' · ' + entry.Login : ''}
            </GlassButton>) : <p>Сохранённых паролей пока нет.</p>}
        </div>
        {record && (confirm ? <div className="actions">
          <span>Удалить выбранную запись?</span>
          <GlassButton onClick={() => send('delete', {id: selected})}>Удалить</GlassButton>
          <GlassButton onClick={() => setConfirm(false)}>Отмена</GlassButton>
        </div> : <div className="actions">
          <GlassButton onClick={() => send('copyEntryPassword', {id: selected})}>Копировать пароль</GlassButton>
          <GlassButton disabled={!record.Login} onClick={() => send('copyLogin', {id: selected})}>Копировать логин</GlassButton>
          <GlassButton onClick={() => send('edit', {id: selected})}>Изменить</GlassButton>
          <GlassButton onClick={() => setConfirm(true)}>Удалить</GlassButton>
        </div>)}
      </GlassCard>}
      {view === 'edit' && <GlassCard className="panel form-panel" {...clearCard}>
        <form onSubmit={save}>
          {[
            ['site', 'Сайт', 'text', 512, true],
            ['login', 'Логин', 'text', 512, false],
            ['password', 'Пароль', 'password', 2048, !editing.id]
          ].map(([name, label, type, limit, required]) =>
            <label key={name}>{label}
              <GlassInput {...field} name={name} aria-label={label} type={type}
                value={editing[name]} maxLength={limit} required={required} autoComplete="off"
                placeholder={name === 'password' && editing.id ? 'Оставь пустым, чтобы сохранить текущий' : ''}
                onChange={event => setEditing({...editing, [name]: event.target.value})}/>
            </label>)}
          <GlassButton type="submit" className="main-action bg-[#303030] text-white" material="tinted">Сохранить</GlassButton>
        </form>
      </GlassCard>}
      <p className="status" aria-live="polite">{status || (busy ? 'Подтверждение Windows Hello…' : '')}</p>
    </main>
  </>;
}

createRoot(document.getElementById('root')).render(<App/>);
