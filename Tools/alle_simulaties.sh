#!/bin/bash
# meet alle simulaties; $1 = uitvoermap
O=$1; mkdir -p $O; R=/home/claude/modeltreinbesturing; mkdir -p /home/claude/sim573; cd /home/claude/sim573
run(){ n=$1; shift; env $EXTRA "$@" timeout 6000 dotnet run --no-build --project $R/Tools/CompileCheck > $O/$n.txt 2>&1; }
run g MARCO2=1 MARCO2_VARIANT=gewoon,streng,uitval & run r MARCO2=1 MARCO2_RUIS=1 & wait
run v MARCO2=1 MARCO2_VUIL=0.05 MARCO2_START=13,8,25 MARCO2_VARIANT=gewoon,streng & run sj MARCO2_STOOTJUK=1 & wait
run h MARCO2_HERVAT=1 & run b MARCO2=1 MARCO2_BALLON=1 & wait
for f in g r v sj h b; do echo "== $f"; grep -E "^MARCO2|STOOTJUK|BALLON" $O/$f.txt | grep -oE "start +[0-9]+ [a-z0-9 ]*:|NIET-voltooid|voltooid|melders [0-9/]+|valse [0-9]+|onder-loc [0-9]+|gebruiker [0-9]+|[0-9]+ min|stootjuk [0-9]+x [0-9]+s" | paste -sd' ' | sed -E 's/(start)/\n\1/g'; done
