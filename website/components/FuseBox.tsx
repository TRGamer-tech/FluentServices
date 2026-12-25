'use client';

import { useEffect, useRef, useState, type ReactNode } from 'react';
import { Icon } from './Icon';

type State = 'running' | 'stopped' | 'paused' | 'changing';
type Service = { id: string; name: string; about: string; startup: string; needs?: string };
type States = Record<string, State>;

// The services in the app's own screenshots.
const services: Service[] = [
  { id: 'BackupAgent', name: 'Backup Agent', about: 'Copies changed documents to the NAS every hour.', startup: 'Automatic (delayed)', needs: 'NasConnection' },
  { id: 'GameServer', name: 'Game Server', about: 'Hosts the Friday round with friends.', startup: 'Manual' },
  { id: 'HomeDashboard', name: 'Home Dashboard', about: 'Serves the dashboard for the tablet in the hallway.', startup: 'Automatic (delayed)' },
  { id: 'MediaIndexer', name: 'Media Indexer', about: 'Keeps the catalogue of films and music up to date.', startup: 'Automatic', needs: 'NasConnection' },
  { id: 'NasConnection', name: 'NAS Connection', about: 'Keeps the shares of the NAS in the cellar connected.', startup: 'Automatic' },
  { id: 'PhotoSync', name: 'Photo Sync', about: 'Mirrors the Pictures folder to the photo share of the NAS.', startup: 'Automatic', needs: 'NasConnection' },
  { id: 'UpsMonitor', name: 'UPS Monitor', about: 'Shuts the computer down before the battery of the UPS is empty.', startup: 'Automatic' },
  { id: 'WeatherStation', name: 'Weather Station', about: 'Collects the readings of the station on the roof.', startup: 'Manual' },
];
const initial: States = {
  BackupAgent: 'running', GameServer: 'stopped', HomeDashboard: 'running', MediaIndexer: 'running',
  NasConnection: 'running', PhotoSync: 'stopped', UpsMonitor: 'running', WeatherStation: 'paused',
};
const byId = (id: string) => services.find(service => service.id === id)!;
const isUp = (state: State) => state === 'running' || state === 'paused';
const wait = (ms: number) => new Promise(resolve => setTimeout(resolve, ms));

type Question = { verb: 'Stop' | 'Restart'; service: Service; also: Service[] };

/** The icon of the app at full size. Its breakers switch the services in the list below it. */
export function FuseBox({ children }: { children: ReactNode }) {
  const [states, setStates] = useState(initial);
  const [touched, setTouched] = useState(false);
  const [photoFailed, setPhotoFailed] = useState(true);
  const [question, setQuestion] = useState<Question | null>(null);
  const [said, setSaid] = useState('');
  const dialog = useRef<HTMLDialogElement>(null);
  const cancel = useRef<HTMLButtonElement>(null);
  // Counts up on a reset, so that whatever was still under way knows it is out of date.
  const round = useRef(0);

  useEffect(() => {
    if (!question) return;
    dialog.current?.showModal();
    // As in the app, Enter cancels.
    cancel.current?.focus();
  }, [question]);

  const set = (ids: string[], state: State) =>
    setStates(old => ({ ...old, ...Object.fromEntries(ids.map(id => [id, state])) }));

  const stop = async (ids: string[]) => {
    const now = round.current;
    set(ids, 'changing');
    await wait(450);
    if (now !== round.current) return false;
    set(ids, 'stopped');
    setSaid(`${ids.map(id => byId(id).name).join(', ')} stopped.`);
    return true;
  };

  // Windows starts what a service needs before the service itself.
  const start = async (ids: string[]) => {
    const now = round.current;
    const needed = ids.flatMap(id => byId(id).needs ?? []).filter(id => states[id] === 'stopped' && !ids.includes(id));
    for (const group of [[...new Set(needed)], ids]) {
      if (!group.length) continue;
      set(group, 'changing');
      await wait(450);
      if (now !== round.current) return;
      set(group, 'running');
    }
    setSaid(`${ids.map(id => byId(id).name).join(', ')} started.`);

    // The one with the problem: it comes up, does not find its share and is gone again.
    if (ids.includes('PhotoSync')) {
      setPhotoFailed(false);
      await wait(1400);
      if (now !== round.current) return;
      set(['PhotoSync'], 'stopped');
      setPhotoFailed(true);
      setSaid('Photo Sync stopped with an error: The network path was not found. (53)');
    }
  };

  const restart = async (service: Service, also: Service[]) => {
    const back = [service, ...also].map(s => s.id);
    if (!(await stop(back))) return;
    const now = round.current;
    for (const id of back) {
      set([id], 'changing');
      await wait(350);
      if (now !== round.current) return;
      set([id], 'running');
    }
    setSaid(`${service.name} restarted.`);
  };

  const carryOut = (verb: Question['verb'], service: Service, also: Service[]) =>
    void (verb === 'Stop' ? stop([...also, service].map(s => s.id)) : restart(service, also));

  const ask = (verb: Question['verb'], service: Service) => {
    setTouched(true);
    const also = services.filter(other => other.needs === service.id && isUp(states[other.id]));
    if (also.length) setQuestion({ verb, service, also });
    else carryOut(verb, service, []);
  };

  const flip = (service: Service) => {
    setTouched(true);
    if (isUp(states[service.id])) ask('Stop', service);
    else void start([service.id]);
  };

  const reset = () => {
    round.current++;
    setStates(initial);
    setPhotoFailed(true);
    setSaid('Everything is back the way it was.');
  };

  return (
    <>
      <div className="box">
        <div className="box-head">{children}</div>
        <div className="breakers" data-boot={!touched || undefined}>
          {services.map((service, index) => {
            const state = states[service.id];
            return (
              <button
                key={service.id}
                className="breaker"
                role="switch"
                aria-checked={isUp(state)}
                aria-label={`${service.name}, ${state}`}
                disabled={state === 'changing'}
                data-state={state}
                style={{ '--i': index } as React.CSSProperties}
                onClick={() => flip(service)}
              >
                <span className="breaker-rim">
                  <span className="breaker-face">
                    <span className="lever" />
                    <span className="mark" />
                  </span>
                </span>
                <span className="breaker-label">{service.name}</span>
              </button>
            );
          })}
        </div>
      </div>

      <div className="list-window">
        <div className="list-head">
          <h2>Pinned</h2>
          <button className="button" onClick={reset}>Put everything back</button>
        </div>
        <ul className="list">
          {services.map(service => {
            const state = states[service.id];
            const amiss = state === 'stopped' && service.startup.startsWith('Automatic');
            const kind = amiss ? 'amiss' : state;
            const failed = service.id === 'PhotoSync' && amiss && photoFailed;
            return (
              <li key={service.id}>
                <span className={`state ${kind}`}>
                  {state === 'changing' ? <span className="ring" /> : <Icon name={kind as 'running'} />}
                </span>
                <span className="list-name">
                  <strong>{service.name}</strong>
                  <small className={failed ? 'critical' : undefined}>
                    {failed ? 'The network path was not found. (53)' : service.about}
                  </small>
                </span>
                <span className="list-state">
                  <span>{state === 'changing' ? 'Working...' : state[0].toUpperCase() + state.slice(1)}</span>
                  <small>{service.startup}</small>
                </span>
                <span className="list-buttons">
                  <button
                    className="icon-button"
                    disabled={state === 'changing'}
                    aria-label={`${isUp(state) ? 'Stop' : 'Start'} ${service.name}`}
                    title={isUp(state) ? 'Stop' : 'Start'}
                    onClick={() => flip(service)}
                  >
                    <Icon name={isUp(state) ? 'stop' : 'play'} />
                  </button>
                  <button
                    className="icon-button"
                    disabled={!isUp(state)}
                    aria-label={`Restart ${service.name}`}
                    title="Restart"
                    onClick={() => ask('Restart', service)}
                  >
                    <Icon name="restart" />
                  </button>
                </span>
              </li>
            );
          })}
        </ul>
        <p className="caption">
          Go on, trip NAS Connection. The real app also asks before it stops a service nothing else depends on, until you
          switch that off. And no, Photo Sync won&rsquo;t stay up. That one is broken on purpose.
        </p>
        <p className="unseen" aria-live="polite">{said}</p>
      </div>

      <dialog ref={dialog} className="dialog" aria-labelledby="dialog-title" onClose={() => setQuestion(null)}>
        {question && (
          <form
            method="dialog"
            onSubmit={event => {
              const button = (event.nativeEvent as SubmitEvent).submitter as HTMLButtonElement | null;
              if (button?.value === 'yes') carryOut(question.verb, question.service, question.also);
            }}
          >
            <div className="dialog-body">
              <h2 id="dialog-title">{question.verb} Service</h2>
              <p>Do you want to {question.verb.toLowerCase()} &lsquo;{question.service.name}&rsquo;?</p>
              <p>
                These running services depend on it and will be {question.verb === 'Stop' ? 'stopped' : 'restarted'} as well:
              </p>
              <ul>{question.also.map(service => <li key={service.id}>{service.name}</li>)}</ul>
            </div>
            <div className="dialog-buttons">
              <button className="button" value="yes">{question.verb}</button>
              <button className="button accent" value="no" ref={cancel}>Cancel</button>
            </div>
          </form>
        )}
      </dialog>
    </>
  );
}
