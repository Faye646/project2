# bash run.sh <worker>: takes jobs from one list until it is empty (frames already there are skipped). Two workers: three fill 16 GB.
cd /e/project2/WhiteModel/BaoTimePreviz90; mkdir -p locks_full
while read -r n args; do
  mkdir locks_full/$n 2>/dev/null || continue
  /e/blender.exe -b BaoTime90.blend -P b9_blender.py -- render --tag full $args </dev/null 2>&1 | grep -E "RENDERED|Error|Traceback" >> full_$1.log
  echo "done $n" >> full_$1.log
done <<'L'
film1 --view film --frames 0-780
film2 --view film --frames 780-1500
film3 --view film --frames 1500-1800
film4 --view film --frames 1800-2101
bun1 --view bun --res 1280x720 --frames 0-1050
bun2 --view bun --res 1280x720 --frames 1050-2101
free1 --view free --res 1280x720 --frames 0-1050
free2 --view free --res 1280x720 --frames 1050-2101
chef1 --view chef --res 1280x720 --frames 0-1050
chef2 --view chef --res 1280x720 --frames 1050-2101
L
