import { expect, test } from 'vitest'
import rules from '../../ZonkGame.FSM.Tests/Fixtures/dice_rules.json'
import { calculateScore } from '../src/score'

test('counts every set of dice like the server', () => {
  const actual = Object.fromEntries(Object.keys(rules).map((dice) => [dice, calculateScore([...dice].map(Number))]))

  expect(actual).toEqual(rules)
})
