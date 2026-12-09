import { useState } from 'react';
import { api } from '../api';
import { PIN_LENGTH, pinProblem } from '../components/AccountMenu';
import { ChangePassword } from '../components/ChangePassword';
import { Card, FormPage, Line, Section } from '../components/FormPage';
import { Keypad } from '../components/Keypad';
import { PinEntry } from '../components/PinEntry';
import { Banner } from '../components/ui';
import { useAuth } from '../state/auth';

/** Who this is, and the two things a person changes about themselves: their password and their PIN. */
export function Profile() {
  const { associate } = useAuth();
  const [passwordDone, setPasswordDone] = useState(false);

  return (
    <FormPage title="Edit profile" back="/" backLabel="station home">
      <Card>
        <Section title="Account">
          <Line label="Name" value={associate?.name ?? ''} />
          <Line label="Username" value={associate?.username ?? ''} />
          <Line label="Employee code" value={associate?.employeeCode ?? ''} />
          <Line label="Role" value={associate?.role ?? ''} />
          <Line label="Branch" value={associate?.branchName ?? ''} />
        </Section>
      </Card>

      <Card>
        <Section title="Change my password">
          {passwordDone ? (
            <Banner tone="info" icon="check_circle">
              Password changed. Use it next time you sign in.
            </Banner>
          ) : (
            <ChangePassword onDone={() => setPasswordDone(true)} />
          )}
        </Section>
      </Card>

      <Card>
        <Section title="Change my PIN">
          <ChangePinForm />
        </Section>
      </Card>
    </FormPage>
  );
}

/** Current PIN first, then the new one twice: a typo here would lock the user out of the quick checks. */
function ChangePinForm() {
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState(false);

  const submit = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.changePin(current, next!);
      setDone(true);
    } catch (caught) {
      setError(pinProblem(caught));
      setCurrent('');
    } finally {
      setBusy(false);
    }
  };

  if (done) {
    return (
      <Banner tone="info" icon="check_circle">
        PIN changed. Use it for settings, hand-back and returns.
      </Banner>
    );
  }

  return (
    <div className="flex flex-col items-center gap-4">
      {error && (
        <div className="w-full">
          <Banner icon="error">{error}</Banner>
        </div>
      )}
      {current.length < PIN_LENGTH ? (
        <>
          <p className="text-[13px] text-outline">Enter your current PIN</p>
          <div className="flex gap-4">
            {Array.from({ length: PIN_LENGTH }, (_, i) => (
              <div key={i} className={`h-4 w-4 rounded-full ${i < current.length ? 'bg-brand' : 'bg-surface-container-highest'}`} />
            ))}
          </div>
          <Keypad
            onDigit={(digit) => {
              setError(null);
              setCurrent((value) => value + digit);
            }}
            onBackspace={() => setCurrent((value) => value.slice(0, -1))}
            onCancel={() => setCurrent('')}
          />
        </>
      ) : (
        <>
          <PinEntry onChange={setNext} />
          <button
            type="button"
            disabled={busy || next === null}
            onClick={() => void submit()}
            className="h-[52px] w-full rounded-xl bg-brand text-[15px] font-semibold text-white disabled:opacity-50"
          >
            Set new PIN
          </button>
        </>
      )}
    </div>
  );
}
