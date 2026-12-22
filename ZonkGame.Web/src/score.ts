const STREETS: [number[], number][] = [
  [[1, 2, 3, 4, 5, 6], 1500],
  [[2, 3, 4, 5, 6], 750],
  [[1, 2, 3, 4, 5], 500],
]

/**
 * Points for the dice set aside, 0 if at least one of them does not score.
 * Only to show the points before the move: the server counts them itself.
 * Mirrors DicesCombinationsExtension.CalculateScore
 */
export function calculateScore(dice: number[]): number {
  const counts = Array<number>(7).fill(0)
  for (const die of dice) counts[die]++

  let best = groupsScore(counts) ?? 0
  for (const [street, points] of STREETS) {
    if (!street.every((die) => counts[die] > 0)) continue
    const rest = groupsScore(counts.map((count, die) => (street.includes(die) ? count - 1 : count)))
    if (rest !== null) best = Math.max(best, points + rest)
  }
  return best
}

function groupsScore(counts: number[]): number | null {
  let score = 0
  for (let die = 1; die <= 6; die++) {
    const count = counts[die]
    if (count >= 3) score += (die === 1 ? 1000 : die * 100) * 2 ** (count - 3)
    else if (die === 1) score += count * 100
    else if (die === 5) score += count * 50
    else if (count > 0) return null
  }
  return score
}
