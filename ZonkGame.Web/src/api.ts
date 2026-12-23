export type ExpectedAction = 'None' | 'SelectDice' | 'Decide'

export type GameEventType =
  /** Three dice of each player, the bigger sum goes first. A tie is thrown again */
  | 'OpeningRolled'
  | 'FirstPlayerChosen'
  | 'TurnStarted'
  | 'DiceRolled'
  | 'TurnFailed'
  | 'DiceSelected'
  | 'TurnContinued'
  | 'TurnStopped'
  | 'TurnEnded'
  | 'Surrendered'
  | 'GameOver'

/** Scores are given after the event */
export interface GameEvent {
  type: GameEventType
  playerId: string
  playerName: string
  dice: number[]
  turnScore: number
  totalScore: number
  remainingDice: number
}

export interface PlaySide {
  playerId: string
  name: string
  totalScore: number
  turnScore: number
  remainingDice: number
}

/** The same as PlayStateResponse on the server */
export interface PlayState {
  gameId: string
  targetScore: number
  expectedAction: ExpectedAction
  you: PlaySide
  opponent: PlaySide
  currentRoll: number[]
  availableCombinations: number[][]
  isGameOver: boolean
  winnerId: string | null
  isOpponentUnavailable: boolean
  isOpponentPerson: boolean
  isOpponentOnline: boolean
  events: GameEvent[]
  /** How many events the whole game has */
  eventCount: number
}

/** The same as InviteResponse on the server */
export interface Invite {
  inviteId: string
  hostName: string
  targetScore: number
  isYours: boolean
  isAccepted: boolean
  /** Only for the players of the game */
  gameId: string | null
}

export class ApiError extends Error {
  constructor(
    readonly status: number,
    message: string,
  ) {
    super(message)
  }
}

const TOKEN_KEY = 'zonk.token'
const NAME_KEY = 'zonk.name'
let token = localStorage.getItem(TOKEN_KEY)

export const hasToken = () => token !== null

export function forgetToken() {
  token = null
  localStorage.removeItem(TOKEN_KEY)
}

/** Texts for the errors that a player can meet while signing up or logging in */
const KNOWN_ERRORS: Record<string, string> = {
  invalid_grant: 'Неверное имя или пароль',
  DuplicateUserName: 'Это имя уже занято',
  DuplicateEmail: 'Эта почта уже занята',
  InvalidUserName: 'В имени можно только латинские буквы, цифры и знаки - . _ @ +',
  InvalidEmail: 'Проверьте адрес почты',
  PasswordTooShort: 'Пароль короче 6 символов',
  PasswordRequiresNonAlphanumeric: 'В пароле нужен знак, например !',
  PasswordRequiresDigit: 'В пароле нужна цифра',
  PasswordRequiresLower: 'В пароле нужна строчная латинская буква',
  PasswordRequiresUpper: 'В пароле нужна заглавная латинская буква',
}

export function describeError(status: number, body: unknown): string {
  const text = findErrorText(body)
  if (text) return text
  if (status === 403) return 'Нет доступа к игре'
  if (status === 404) return 'Партия не найдена'
  if (status >= 500) return 'Сервер не отвечает'
  return `Ошибка сервера ${status}`
}

function findErrorText(body: unknown): string | null {
  if (Array.isArray(body)) {
    const texts = body.map(findErrorText).filter((text) => text !== null)
    return texts.length ? texts.join('. ') : null
  }
  if (typeof body !== 'object' || body === null) return null

  const fields = body as Record<string, unknown>
  const code = fields.error ?? fields.Code ?? fields.code
  if (typeof code !== 'string') return null
  const fallback = fields.error_description ?? fields.Description ?? fields.description
  return KNOWN_ERRORS[code] ?? (typeof fallback === 'string' ? fallback : code)
}

async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
  let response: Response
  try {
    response = await fetch(path, init)
  } catch {
    throw new ApiError(0, 'Сервер не отвечает')
  }

  const json: unknown = await response.json().catch(() => null)
  // Every answer except the token is wrapped into { StatusCode, LogId, Response }
  const body = typeof json === 'object' && json !== null && 'Response' in json ? json.Response : json
  if (!response.ok) throw new ApiError(response.status, describeError(response.status, body))

  return body as T
}

function play<T = PlayState>(method: 'GET' | 'POST', path: string, body?: object): Promise<T> {
  return request<T>(`/Play/${path}`, {
    method,
    headers: {
      Authorization: `Bearer ${token}`,
      ...(body && { 'Content-Type': 'application/json' }),
    },
    body: body && JSON.stringify(body),
  })
}

export async function logIn(username: string, password: string) {
  const answer = await request<{ access_token: string }>('/auth/token', {
    method: 'POST',
    body: new URLSearchParams({ grant_type: 'password', username, password }),
  })
  token = answer.access_token
  localStorage.setItem(TOKEN_KEY, token)
  localStorage.setItem(NAME_KEY, username)
}

export async function signUp(username: string, email: string, password: string) {
  await request('/auth/signup', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ username, email, password }),
  })
}

export const newGame = (difficulty: number, targetScore: number) =>
  play('POST', 'NewGame', { difficulty, targetScore })
/** With after the answer has the events that follow the first ones, without it there are no events */
export const getState = (gameId: string, after?: number) =>
  play('GET', `GetState?gameId=${gameId}${after === undefined ? '' : `&after=${after}`}`)
export const surrender = (gameId: string) => play('POST', `Surrender?gameId=${gameId}`)
export const resume = (gameId: string) => play('POST', `Resume?gameId=${gameId}`)
export const selectDice = (gameId: string, dice: number[]) => play('POST', 'SelectDice', { gameId, dice })
export const decide = (gameId: string, shouldContinue: boolean) =>
  play('POST', 'Decide', { gameId, shouldContinue })

/** The other player sees this name */
const getName = () => localStorage.getItem(NAME_KEY) ?? undefined

/** Explains the refusals in the words of an invitation, not of a game */
async function explain<T>(answer: Promise<T>): Promise<T> {
  try {
    return await answer
  } catch (error) {
    if (error instanceof ApiError && error.status === 404)
      throw new ApiError(404, 'Приглашение больше не действует')
    if (error instanceof ApiError && error.status === 409)
      throw new ApiError(409, 'По этому приглашению уже играют')
    throw error
  }
}

export const createInvite = (targetScore: number) =>
  play<Invite>('POST', 'CreateInvite', { targetScore, playerName: getName() })
export const getInvite = (inviteId: string) => explain(play<Invite>('GET', `GetInvite?inviteId=${inviteId}`))
export const acceptInvite = (inviteId: string) =>
  explain(play('POST', 'AcceptInvite', { inviteId, playerName: getName() }))
export const cancelInvite = (inviteId: string) =>
  explain(play<Invite>('POST', `CancelInvite?inviteId=${inviteId}`))
