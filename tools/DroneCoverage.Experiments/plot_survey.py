"""Побудова графіків за результатами --survey. Запускайте з кореня репозиторію."""
import csv
from collections import defaultdict
from pathlib import Path

import matplotlib.pyplot as plt
from matplotlib.backends.backend_pdf import PdfPages

plt.rcParams["pdf.fonttype"] = 42

directory = Path("artifacts/experiments/survey")
with (directory / "runs.csv").open() as stream:
    runs = list(csv.DictReader(stream))
traces = defaultdict(list)
with (directory / "coverage.csv").open() as stream:
    for row in csv.DictReader(stream):
        traces[row["run"]].append((float(row["time_s"]), float(row["coverage_pct"])))

palette = dict(zip(("RowBands", "ContiguousSweep", "VoronoiTreeWalk", "ObstacleTreeWalk"),
                   ("#206fa3", "#cb6919", "#8055a1", "#168272")))
planner_labels = {
    "RowBands": "Поділ на смуги",
    "ContiguousSweep": "Поділ суцільного маршруту",
    "VoronoiTreeWalk": "Обхід дерев у зонах Вороного",
    "ObstacleTreeWalk": "Обхід дерев з урахуванням перешкод",
}
layout_labels = {
    "SeededPassage": "Стіна з проходом",
    "SeededWoodland": "Лісиста місцевість",
}

with PdfPages(directory / "survey-comparison.pdf") as pdf:
    for layout, seed in dict.fromkeys((r["layout"], r["seed"]) for r in runs):
        group = [r for r in runs if (r["layout"], r["seed"]) == (layout, seed)]
        fig, axes = plt.subplots(3, 4, figsize=(15, 8), constrained_layout=True,
                                 sharex="col", gridspec_kw={"width_ratios": [2, 1, 1, 1]})
        fig.suptitle(f"{layout_labels.get(layout, layout)}   ·   Початкове значення генератора: {seed}", fontsize=17)
        for ax, title in zip(axes[0], ("Обстежена територія (%)", "Час до 95 % покриття (с)",
                                      "Сумарна відстань (од.)", "Покриття кількома БПЛА (%)")):
            ax.set_title(title)
        for axrow, (failed, recovery, label) in zip(axes, (
                ("0", "False", "Усі БПЛА активні"), ("2", "False", "Відмова без перерозподілу"),
                ("2", "True", "Відмова з перерозподілом"))):
            curve, *metrics = axrow
            curve.set_ylabel(label)
            curve.set_ylim(0, 103)
            curve.axhline(95, color="gray", linewidth=.7, linestyle=":")
            for r in group:
                if (r["failed_drone"], r["recovery"]) != (failed, recovery):
                    continue
                name = r["planner"]
                color = palette[name]
                times, coverage = zip(*traces[r["run"]])
                curve.step(times, coverage, where="post", color=color, label=planner_labels[name])
                for ax, key in zip(metrics, ("time_95_s", "distance", "overlap_pct")):
                    y = list(palette).index(name)
                    if r[key]:
                        ax.plot(float(r[key]), y, "o", color=color)
                    else:
                        ax.text(.03, y, "не досягнуто", va="center", color=color,
                                transform=ax.get_yaxis_transform())
                    ax.set_ylim(3.6, -.6)
                    ax.set_yticks([])
            for ax in axrow:
                ax.grid(axis="x", alpha=.2)
        for ax, key in zip(axes[0], ("finish_s", "time_95_s", "distance", "overlap_pct")):
            maximum = max((float(r[key]) for r in group if r[key]), default=1)
            ax.set_xlim(0, max(1, maximum) * 1.06)
        axes[-1, 0].set_xlabel("Час моделювання (с)")
        axes[-1, 0].legend(loc="upper left", bbox_to_anchor=(0, -.24), ncol=2,
                           fontsize=9, frameon=False)
        pdf.savefig(fig)
        plt.close(fig)
