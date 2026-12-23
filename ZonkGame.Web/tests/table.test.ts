import { expect, test } from 'vitest'
import type { GameEvent, GameEventType, PlayState } from '../src/api'
import { applyEvent, createTable, getFrames, getSelectedScore, isLoose, restoreTable, type Table } from '../src/table'

const state = (fields: Partial<PlayState> = {}): PlayState => ({
  gameId: 'game',
  targetScore: 3000,
  expectedAction: 'SelectDice',
  you: { playerId: 'me', name: 'Me', totalScore: 0, turnScore: 0, remainingDice: 6 },
  opponent: { playerId: 'bot', name: 'Bot', totalScore: 0, turnScore: 0, remainingDice: 6 },
  currentRoll: [],
  availableCombinations: [],
  isGameOver: false,
  winnerId: null,
  isOpponentUnavailable: false,
  isOpponentPerson: false,
  isOpponentOnline: true,
  eventCount: 0,
  events: [],
  ...fields,
})

const event = (type: GameEventType, dice: number[] = [], fields: Partial<GameEvent> = {}): GameEvent => ({
  type,
  playerId: 'me',
  playerName: 'Me',
  dice,
  turnScore: 0,
  totalScore: 0,
  remainingDice: 6,
  ...fields,
})

const play = (...events: GameEvent[]) => events.reduce(applyEvent, createTable(state()))
const loose = (table: Table) => table.you.dice.filter(isLoose).map((die) => die.value)
const held = (table: Table) => table.you.dice.filter((die) => die.held !== null).map((die) => die.value)

test('sets aside the dice the player pointed at', () => {
  const table = play(event('DiceRolled', [5, 2, 5, 3, 1, 1]))
  table.you.dice[2].selected = true

  const next = applyEvent(table, event('DiceSelected', [5]))

  expect(next.you.dice.map((die) => die.held)).toEqual([null, null, 0, null, null, null])
  expect(next.you.dice.some((die) => die.selected)).toBe(false)
})

test('throws only the dice left on the board', () => {
  const table = play(
    event('DiceRolled', [5, 2, 5, 3, 1, 1]),
    event('DiceSelected', [1, 1]),
    event('DiceRolled', [6, 6, 4, 2]),
  )

  expect(loose(table)).toEqual([6, 6, 4, 2])
  expect(held(table)).toEqual([1, 1])
})

test('throws all the dice again after all were set aside', () => {
  const table = play(
    event('DiceRolled', [1, 2, 3, 4, 5, 6]),
    event('DiceSelected', [1, 2, 3, 4, 5, 6]),
    event('DiceRolled', [2, 2, 3, 3, 4, 1]),
  )

  expect(loose(table)).toEqual([2, 2, 3, 3, 4, 1])
})

test('keeps the saved dice if they match the state', () => {
  const saved = play(
    event('DiceRolled', [5, 2, 5, 3, 1, 1]),
    event('DiceSelected', [1, 1]),
    event('DiceRolled', [6, 5, 4, 2]),
  )

  const table = restoreTable(state({ currentRoll: [6, 5, 4, 2] }), saved)

  expect(held(table)).toEqual([1, 1])
})

test('shows only the thrown dice if the saved table is lost or old', () => {
  const old = play(event('DiceRolled', [5, 2, 5, 3, 1, 1]))

  for (const saved of [null, old]) {
    const table = restoreTable(state({ currentRoll: [6, 5, 4] }), saved)
    expect(loose(table)).toEqual([6, 5, 4])
    expect(held(table)).toEqual([])
  }
})

test('takes the dice of the opponent apart from yours', () => {
  const table = play(
    event('DiceRolled', [1, 2, 3, 4, 6, 6]),
    event('DiceRolled', [5, 5, 5, 2, 2, 3], { playerId: 'bot' }),
    event('DiceSelected', [5, 5, 5], { playerId: 'bot', turnScore: 500 }),
  )

  expect(loose(table)).toEqual([1, 2, 3, 4, 6, 6])
  expect(table.opponent.dice.filter(isLoose).map((die) => die.value)).toEqual([2, 2, 3])
  expect(table.opponent.turn).toBe(500)
})

test('shows the throw for the first move, throws again after a tie', () => {
  const bot = { playerId: 'bot' }
  const first = play(event('OpeningRolled', [1, 2, 3]))
  expect(first.message).toBe('Кто ходит первым: вы 6')
  expect(loose(first)).toEqual([1, 2, 3])
  expect(first.opponent.dice.some(isLoose)).toBe(false)

  const tie = applyEvent(first, event('OpeningRolled', [2, 2, 2], bot))
  expect(tie.message).toBe('Кто ходит первым: вы 6, соперник 6. Ещё раз!')

  const second = applyEvent(tie, event('OpeningRolled', [1, 1, 1]))
  expect(second.message).toBe('Кто ходит первым: вы 3')

  const chosen = [event('OpeningRolled', [6, 6, 5], bot), event('FirstPlayerChosen', [], bot)].reduce(applyEvent, second)
  expect(chosen.message).toBe('Первый ход за соперником')

  const turn = applyEvent(chosen, event('DiceRolled', [1, 2, 3, 4, 6, 6], bot))
  expect(turn.opponent.dice.filter(isLoose)).toHaveLength(6)
  expect(loose(turn)).toEqual([])
})

test('tells what the opponent set aside', () => {
  const bot = { playerId: 'bot' }
  const table = play(event('DiceRolled', [1, 5, 3, 4, 6, 6], bot), event('DiceSelected', [1, 5], bot))

  expect(table.message).toBe('Соперник отложил 1, 5: +150')
})

test('shows the choice of the opponent before the dice are set aside', () => {
  const bot = { playerId: 'bot' }
  const table = play(event('DiceRolled', [1, 5, 5, 4, 6, 6], bot))

  const [choice, result] = getFrames(table, event('DiceSelected', [5, 1], bot)).map((frame) => frame.table)

  expect(choice.opponent.dice.map((die) => die.selected)).toEqual([true, true, false, false, false, false])
  expect(getSelectedScore(choice.opponent)).toBe(150)
  expect(getSelectedScore(result.opponent)).toBe(0)
  expect(result.opponent.dice.filter((die) => die.held !== null).map((die) => die.value)).toEqual([1, 5])
})

test('has no text in your turn and shows the lost points', () => {
  const start = play(
    event('DiceRolled', [1, 5, 3, 4, 6, 6]),
    event('DiceSelected', [1], { turnScore: 100 }),
    event('TurnContinued', [], { turnScore: 100 }),
    event('DiceRolled', [2, 3, 3, 4, 6], { turnScore: 100 }),
  )
  expect(start.message).toBe('')

  const failed = applyEvent(start, event('TurnFailed'))
  expect(failed).toMatchObject({ message: '', you: { turn: 100, isLost: true } })

  const ended = applyEvent(failed, event('TurnEnded'))
  expect(ended.you).toMatchObject({ turn: 0, isLost: false })
})

test('waits for the move of another person', () => {
  const waiting = { expectedAction: 'None', isOpponentPerson: true } as const

  expect(restoreTable(state(waiting), null).message).toBe('Ходит соперник')
  expect(restoreTable(state({ ...waiting, isOpponentOnline: false }), null).message).toMatch('отошёл')

  const table = restoreTable(state({ ...waiting, currentRoll: [1, 1, 2, 3, 4, 6], eventCount: 7 }), null)
  expect(table.opponent.dice.map((die) => die.value)).toEqual([1, 1, 2, 3, 4, 6])
  expect(table.eventCount).toBe(7)
})

test('tells that the opponent gave up', () => {
  const bot = { playerId: 'bot' }
  const over = state({ expectedAction: 'None', isGameOver: true, winnerId: 'me' })

  const won = play(event('Surrendered', [], bot), event('GameOver'))
  expect(won.message).toMatch('Соперник сдался')
  expect(restoreTable(over, won).message).toBe(won.message)

  const lost = play(event('Surrendered'), event('GameOver', [], bot))
  expect(lost.message).toBe('Соперник победил')
})
