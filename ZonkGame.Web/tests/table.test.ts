import { expect, test } from 'vitest'
import type { GameEvent, GameEventType, PlayState } from '../src/api'
import { applyEvent, createTable, isLoose, restoreTable, type Table } from '../src/table'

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
