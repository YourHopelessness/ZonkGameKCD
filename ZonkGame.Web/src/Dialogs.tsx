import { useRef, useState, type FormEvent, type ReactNode } from 'react'
import { ApiError, logIn, signUp, type Invite } from './api'

/** The last one is a person, the others are the difficulties of the AI */
const OPPONENTS = ['Новичок', 'Бывалый', 'Мастер', 'Друг']
const PERSON = 3
const TARGETS = [2000, 3000, 4000, 6000]
const SETTINGS_KEY = 'zonk.settings'

function useSubmit(action: () => Promise<void>) {
  const [error, setError] = useState('')
  const [isSending, setSending] = useState(false)

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    setSending(true)
    setError('')
    try {
      await action()
    } catch (reason) {
      setError(reason instanceof ApiError ? reason.message : 'Что-то пошло не так')
    }
    setSending(false)
  }
  return { error, isSending, submit }
}

function Paper({ title, children }: { title: string; children: ReactNode }) {
  return (
    <div className="veil">
      <div className="paper" role="dialog" aria-modal="true" aria-label={title}>
        <h1>{title}</h1>
        {children}
      </div>
    </div>
  )
}

export function LoginDialog({ onEnter }: { onEnter: () => void }) {
  const [isNew, setNew] = useState(false)
  const [name, setName] = useState('')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')

  const { error, isSending, submit } = useSubmit(async () => {
    if (isNew) await signUp(name, email, password)
    await logIn(name, password)
    onEnter()
  })

  return (
    <Paper title={isNew ? 'Новый игрок' : 'Вход'}>
      <form onSubmit={submit}>
        <label>
          Имя
          <input value={name} onChange={(e) => setName(e.target.value)} autoComplete="username" required autoFocus />
        </label>
        {isNew && (
          <label>
            Почта
            <input
              type="email"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              autoComplete="email"
              required
            />
          </label>
        )}
        <label>
          Пароль
          <input
            type="password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            autoComplete={isNew ? 'new-password' : 'current-password'}
            required
          />
        </label>
        <p className="error" role="alert">
          {error}
        </p>
        <button className="main" disabled={isSending}>
          {isNew ? 'Сесть за стол' : 'Войти'}
        </button>
      </form>
      <button className="link" onClick={() => setNew(!isNew)}>
        {isNew ? 'У меня уже есть имя' : 'Я здесь впервые'}
      </button>
    </Paper>
  )
}

const LEAVING_WARNING = 'Идёт партия с другим игроком. Если начать новую, в этой победит он.'

interface NewGameDialogProps {
  /** Why the invitation did not work */
  notice: string
  onStart: (difficulty: number, target: number) => Promise<void>
  onInvite: (target: number) => Promise<void>
  /** Given only while a game with another person goes on */
  onSurrender?: () => Promise<void>
  /** Not given if there is no game to return to */
  onClose?: () => void
  onLogOut: () => void
}

export function NewGameDialog({ notice, onStart, onInvite, onSurrender, onClose, onLogOut }: NewGameDialogProps) {
  const [saved] = useState(() => {
    const [difficulty, target] = (localStorage.getItem(SETTINGS_KEY) ?? '').split(',').map(Number)
    return TARGETS.includes(target) ? { difficulty, target } : { difficulty: 1, target: 3000 }
  })
  const [difficulty, setDifficulty] = useState(saved.difficulty)
  const [target, setTarget] = useState(saved.target)

  const { error, isSending, submit } = useSubmit(() => {
    localStorage.setItem(SETTINGS_KEY, `${difficulty},${target}`)
    return difficulty === PERSON ? onInvite(target) : onStart(difficulty, target)
  })

  return (
    <Paper title="Новая партия">
      <form onSubmit={submit}>
        <fieldset>
          <legend>Соперник</legend>
          {OPPONENTS.map((name, value) => (
            <label key={value} className="choice">
              <input
                type="radio"
                name="difficulty"
                checked={difficulty === value}
                onChange={() => setDifficulty(value)}
                autoFocus={difficulty === value}
              />
              <span>{name}</span>
            </label>
          ))}
        </fieldset>
        <fieldset>
          <legend>Играем до</legend>
          {TARGETS.map((value) => (
            <label key={value} className="choice">
              <input type="radio" name="target" checked={target === value} onChange={() => setTarget(value)} />
              <span>{value}</span>
            </label>
          ))}
        </fieldset>
        <p className="error" role="alert">
          {error || notice || (onSurrender && LEAVING_WARNING)}
        </p>
        <button className="main" disabled={isSending}>
          {difficulty === PERSON ? 'Пригласить' : 'Начать'}
        </button>
      </form>
      <div className="links">
        {onSurrender && (
          <button className="link" onClick={() => void onSurrender()}>
            Сдаться
          </button>
        )}
        {onClose && (
          <button className="link" onClick={onClose}>
            Вернуться к игре
          </button>
        )}
        <button className="link" onClick={onLogOut}>
          Выйти
        </button>
      </div>
    </Paper>
  )
}

interface WaitingDialogProps {
  target: number
  link: string
  onCancel: () => Promise<void>
}

/** For the one who invites, closes by itself when the invitation is accepted */
export function WaitingDialog({ target, link, onCancel }: WaitingDialogProps) {
  const [isCopied, setCopied] = useState(false)
  const input = useRef<HTMLInputElement>(null)
  const { error, isSending, submit } = useSubmit(onCancel)

  const copy = async () => {
    input.current?.select()
    try {
      await navigator.clipboard.writeText(link)
    } catch {
      // Without https the browser gives no clipboard, only this old way
      if (!document.execCommand('copy')) return
    }
    setCopied(true)
  }

  return (
    <Paper title="Ждём соперника">
      <p>Отправьте ссылку тому, с кем хотите сыграть. Партия до {target} начнётся, как только соперник сядет за стол.</p>
      <input ref={input} value={link} readOnly aria-label="Ссылка на партию" onFocus={(e) => e.target.select()} />
      {location.hostname === 'localhost' && (
        <p className="hint">С адресом localhost ссылка откроется только на этом компьютере.</p>
      )}
      <form onSubmit={submit}>
        <p className="error" role="alert">
          {error}
        </p>
        <button type="button" className="main" onClick={() => void copy()} autoFocus>
          {isCopied ? 'Скопировано' : 'Скопировать ссылку'}
        </button>
        <button className="link" disabled={isSending}>
          Отменить приглашение
        </button>
      </form>
    </Paper>
  )
}

interface InviteDialogProps {
  invite: Invite
  /** Another game with a person goes on */
  isLeaving: boolean
  onAccept: (inviteId: string) => Promise<void>
  onDecline: () => Promise<void>
}

/** For the one who opened the link of an invitation */
export function InviteDialog({ invite, isLeaving, onAccept, onDecline }: InviteDialogProps) {
  const { error, isSending, submit } = useSubmit(() => onAccept(invite.inviteId))

  return (
    <Paper title="Вас зовут играть">
      <p>
        <b>{invite.hostName}</b> предлагает партию до {invite.targetScore}.
      </p>
      <form onSubmit={submit}>
        <p className="error" role="alert">
          {error || (isLeaving && LEAVING_WARNING)}
        </p>
        <button className="main" disabled={isSending} autoFocus>
          Сесть за стол
        </button>
      </form>
      <button className="link" onClick={() => void onDecline()}>
        Отказаться
      </button>
    </Paper>
  )
}
