import { useState, type FormEvent, type ReactNode } from 'react'
import { ApiError, logIn, signUp } from './api'

const DIFFICULTIES = ['Новичок', 'Бывалый', 'Мастер']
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

interface NewGameDialogProps {
  onStart: (difficulty: number, target: number) => Promise<void>
  /** Not given if there is no game to return to */
  onClose?: () => void
  onLogOut: () => void
}

export function NewGameDialog({ onStart, onClose, onLogOut }: NewGameDialogProps) {
  const [saved] = useState(() => {
    const [difficulty, target] = (localStorage.getItem(SETTINGS_KEY) ?? '').split(',').map(Number)
    return TARGETS.includes(target) ? { difficulty, target } : { difficulty: 1, target: 3000 }
  })
  const [difficulty, setDifficulty] = useState(saved.difficulty)
  const [target, setTarget] = useState(saved.target)

  const { error, isSending, submit } = useSubmit(() => {
    localStorage.setItem(SETTINGS_KEY, `${difficulty},${target}`)
    return onStart(difficulty, target)
  })

  return (
    <Paper title="Новая партия">
      <form onSubmit={submit}>
        <fieldset>
          <legend>Соперник</legend>
          {DIFFICULTIES.map((name, value) => (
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
          {error}
        </p>
        <button className="main" disabled={isSending}>
          Начать
        </button>
      </form>
      <div className="links">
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
