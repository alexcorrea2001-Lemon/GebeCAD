# Historial de versiones

## [1.1.1]

Arreglos de la 1.1.0, y «Digitalizar foto» con todas las fotos que quieras.

**Arreglado**

- **Imprimir**: al quitar la última pieza con el papel en hojas, la app se quedaba colgada. Ahora pide que marques alguna.
- **Digitalizar foto**: al pasar el ratón por una pieza con una punta de esquina (una manga, un bajo) salía «La línea no tiene puntos».
- **Digitalizar foto**: al arrastrar fotos con la ventana de elegir archivos abierta, esa ventana se quedaba encima. Ahora se cierra sola.
- **Buscar actualizaciones**: si GitHub no deja preguntar más (el aviso «respondió 403»), la app mira la versión en su página normal. Si tampoco puede, dice a qué hora probar y abre la página de descarga.

**Digitalizar foto con varias fotos**

- **Sin máximo**: elige o arrastra todas las que quieras, de una vez o en varias, también una carpeta entera.
- **Se ven todas**: están en fila arriba. Con un clic ves cada foto con sus piezas, y las puedes retocar antes de crear nada.
- **Dos fotos de las mismas piezas** se juntan solas para medir mejor, como hasta ahora. Si se equivoca, pulsa «Son otras piezas».
- Si una foto falla, las demás siguen, y esa dice qué le pasa.
- «Crear» mete las piezas de todas las fotos a la vez, y se deshace de una vez.

## [1.1.0]

«Digitalizar foto» con patrones usados, y Ajustes nuevo.

**Digitalizar foto**

- **Papel en mal estado**: dobleces, arrugas, sombras y celo ya no meten el borde hacia dentro. Lo que está roto se marca, para que lo revises.
- **Piquetes**: el borde pasa recto por encima y ahí queda puesto un piquete. Las rayitas a lápiz junto al borde se proponen como piquetes, y tú las aceptas o las quitas.
- **Lados cortos y puntas de esquina**: los de la bocamanga, el bajo o una vista salen con su costura. Antes bloqueaban la pieza entera.
- **La pieza ya no se bloquea**: si en un lado no cabe el margen, ese lado sale en rojo y el aviso dice cuál es. Los demás siguen con su costura.
- **Arreglar a mano**: arrastra las esquinas y los puntos del borde, endereza un trozo con dos clics y pon o quita piquetes. Con Deshacer y Rehacer (Ctrl+Z y Ctrl+Y).
- El canto de la mesa y las manchas de luz del suelo ya no salen como piezas.
- Los números de los lados cortos no se montan unos encima de otros.

**Ajustes**

- **Ventana nueva**, con apartados a la izquierda. El modo de color y los colores se eligen viéndolos.
- **«Buscar actualizaciones» y «Acerca de» están ahora en Ajustes**, y ya no en Ver › Ayuda. El resultado de la búsqueda sale en la misma ventana. Con Ctrl+K se siguen encontrando.

## [1.0.0]

La primera versión completa. No trae herramientas nuevas.

- **Licencia**: GEBECAD es gratis para todos, también en talleres y empresas, y puedes vender la ropa que hagas con él. Lo que no se puede es vender el programa. La licencia es Apache 2.0 con Commons Clause, y se instala con el programa.
- **Página del proyecto nueva**: cuenta todo lo que hace la app, con capturas.

**Arreglado**

- **La línea de corte con una pinza en un lado curvo**: se cruzaba junto a la boca de la pinza y podía torcer la esquina de al lado. Ahora sale limpia, también en los patrones que ya tenías guardados.
- En algunos sitios de una curva no te dejaba poner la pinza y decía que una pata cruzaba el contorno. Ya se puede.

## [0.54.0]

Costuras, escalado y detalles.

**Costuras**

- **Huecos en la pieza** (Hueco con margen): una ventana o un ojal grande dentro de la pieza, con su margen de costura. El margen va hacia dentro del hueco. Sale en el papel, en el DXF y en la marcada, y ahí puedes meter otra pieza dentro.
- **Tres esquinas más**: sobre, escalón inclinado y espejo recortado.
- **Unir piezas**: eliges qué escalado se queda en la unión. Si los lados no miden lo mismo, puedes casarlos por el sitio que quieras de cada uno.
- **Copia sin costura** (Cambiar costura y corte): sale al lado una copia sin margen, y la pieza no cambia.

**Escalado**

- **Mover una talla**: con todas a la vista, coges el punto de una sola y lo llevas a otro sitio. Las demás no cambian.
- **Sacar una talla**: una talla sale como pieza suelta, que ya no crece.
- **Más de una línea de hilo por pieza**. Cada punto dice con cuál crece.
- **Las letras de los puntos ya hacen algo**: escalar con la media, apilar las tallas por un punto, girarlas, hacer esquina o curva y dejar hueco en la marcada. En los datos del punto pone lo que hace cada una. Las cuatro que son de otras máquinas (E, K, L y M) se guardan y nada más.
- **Reglas**: la ventana dice qué piezas usa cada una, y puedes cambiarle el número.

**Colores y textos**

- **Colores**: piezas rellenas, y un color a tu gusto para cada pieza, cada talla y cada tipo de piquete.
- **Frases hechas**: guardas los textos que más usas y los pones sin escribirlos.
- **Texto por línea**: un texto que sigue una línea y se mueve con ella.

**Más cosas**

- **Cambiar largo**, por las dos puntas a la vez.
- **Holgura en línea**, solo hasta una línea de dentro. De ella para allá no cambia nada.
- **Taladro** solo en una mitad de una pieza simétrica.
- **Caminar piezas**: puedes saltarte un trozo, que no cuenta en el recorrido.
- **Marcada**: «Solo el casado» deja a la vista las líneas de casado, para encontrar la que falla.
- **Imprimir**: la talla, escrita en cada lado de la pieza.
- **El imán**: en Ajustes eliges desde qué distancia atrae.
- Cada pieza guarda la fecha en que se tocó por última vez.

**Arreglado**

- Al cortar una línea de dentro se perdía su letra.

## [0.53.0]

Lo que marcas se respeta y lo que ves es lo que sale.

**Nuevo**

- **Crear trazo calca de verdad.** Vas haciendo clic en las líneas que rodean la pieza nueva, aunque se crucen, sigan de largo o sean de piezas distintas: cada una se corta sola en el cruce. Después marcas las líneas de dentro que quieras llevarte, y la pieza va con el ratón hasta que haces clic donde la quieres. Tiene sus propias líneas, así que el molde no cambia. Puedes decir si lo calcado es la línea de costura o la de corte.
- **Curva 2 puntos, libre.** Al mover el ratón, la curva pasa por donde lo tengas, hacia cualquier lado. También puedes escribir el punto por el que pasa. La forma de antes sigue en «Recta por el centro (flecha)».

**Cambia**

- **El cajetín enseña solo lo que hace falta.** Cada herramienta pide sus datos y ninguno más, según lo que tengas elegido. Lo que se usa poco está en «Más opciones». Ya no hay casillas grises que no sirven.
- **Rectángulo**: solo ancho y alto. La esquina del primer clic no se mueve, y el rectángulo crece hacia donde esté el ratón. Si escribes solo una medida, la otra la pones con el ratón.

**Arreglado**

- **Al escribir una medida, la herramienta se olvidaba de lo que ya habías marcado** y el resultado salía en otro sitio. Pasaba en Rectángulo y en otras, como Cambiar largo, Ajustar pinza o Pinza de doble punta. Ahora lo marcado se queda.
- **Lo que se ve es lo que sale**, igual con «Aplicar» que con un clic en el lienzo. Si para mover o desplazar escribes solo X, la otra cuenta como 0, y así se ve en el dibujo.
- **Lo escrito cuenta siempre.** En Mover pieza, Girar pieza, Girar línea, Caminar pieza o Añadir punto, el clic no hacía caso de la medida escrita. En Pinza, Perpendicular, Tangente, Empalme, Círculo y Fijar y girar, Ini y Fin no valían si los escribías después de elegir la línea.
- **«Aplicar» e Intro ya sirven en Paralela, Mover paralelo, Empalme, Redondear esquina, Círculo, Perpendicular, Tangente, Pinza con holgura, Varias pinzas iguales y Esquina del margen.** Con el dibujo a la vista, lo hacen. Antes solo repetían la ayuda y había que hacer otro clic.
- **Se ve antes de hacerlo** en Mover puntos al escribir cuánto, Redondear esquina con el radio escrito, Girar pieza con un paso fijo y Pliegue al llegar al otro borde.
- **Punto y Marcar punto**: si escribes solo X o solo Y, el clic la respeta y el ratón pone la otra.
- «Mover pieza» ponía el nombre de un dato en otro.
- La ayuda de «Importar DXF» decía que solo traía la talla base. Trae todas.

## [0.52.2]

La app entiende la mano rápida.

**Arreglado**

- **Líneas minúsculas sin querer.** Si hacías clic y te ibas muy rápido, «Línea» creía que estabas arrastrando y dejaba una línea muy corta. Ahora es un clic, y la línea sigue contigo hasta el siguiente. Les pasaba lo mismo a otras herramientas, como Rectángulo, Medir, Círculo o Mover línea. Dibujar arrastrando se sigue pudiendo: con el botón pulsado un momento.
- **Puntos y piezas que se movían solos.** Lo mismo con «Seleccionar», y al elegir una pieza en la marcada: ahora con un clic rápido solo se elige.
- **Dos clics seguidos son dos clics** donde cada clic hace una cosa, como en «Ocultar líneas». Antes el segundo se perdía. En las herramientas que se terminan con doble clic, como Curva, no cambia nada.
- **El botón de una herramienta** la pone y la quita también si lo pulsas dos veces seguidas.

## [0.52.1]

Sin tirones, y se sale de cualquier herramienta.

**Arreglado**

- **Tirones al mover el ratón.** Con «Línea» y otras 23 herramientas, la ventana se paraba un momento cada segundo y pico mientras dibujabas. Ya no.
- **De cerca, el dibujo va igual de ligero.** Antes, cuanto más acercabas, más trabajo le costaba.
- **Marcada con muchas piezas**: elegir una podía tardar varios segundos y arrastrarla iba a saltos. Ahora responde al momento.
- **Salir de una herramienta.** Antes solo se podía pulsando «Seleccionar». Ahora se sale de todas así:
  - Con **Esc**. Si tenías algo a medias, el primer Esc lo deja sin hacer y el siguiente sale.
  - Con el botón derecho y **«Cancelar y salir»**. También con «Aceptar», si no queda nada que aceptar.
  - Pulsando otra vez **su botón**, el que está marcado.
- En la marcada, pulsar otra vez el botón de una línea de guía también la deja.

## [0.52.0]

Órdenes: escribes lo que se pide y la app lo reparte en marcadas, con sus tallas y sus capas.

**Nuevo**

- **Repartir la orden** (Orden de producción): pones las prendas de cada talla, cuántas capas se pueden tender y cuántas prendas caben en una marcada, y salen solas las marcadas que hacen falta. Sale justo lo que se pide, con los menos tendidos posibles. Arriba ves la mesa de corte con cada montón de tela, y cambia mientras escribes.
- **Se puede cambiar a mano**: las prendas y las capas de cada marcada, o añadir y quitar. Al momento dice qué falta y qué sobra.
- **Colores**: la orden puede llevar varios, cada uno con sus cantidades. Los que llevan las mismas tallas se tienden juntos. Si a una tela el color le da igual, como un forro, se corta todo junto.
- **Hacer las marcadas** las crea en «Marcada», cada una con su número: Principal 1, Principal 2… Si cambia la orden, las que siguen valiendo se quedan con todo colocado.
- **Variantes** (Producción › Variantes): la misma prenda con otras piezas o con alguna de otra tela, sin hacer otro patrón. Manga larga y manga corta, por ejemplo. Se piden en la orden y en la marcada como un modelo más, y el costo dice lo que sale cada una.
- **Otros modelos en la orden**: también se piden las prendas de los patrones añadidos a la marcada.
- **Telas guardadas** (Tela y permisos): guardas una tela con su nombre, con su ancho, cómo se tiende, lo que deja, lo que encoge, sus rayas, sus capas y los huecos de cada tipo de pieza. Después la eliges en cualquier patrón, en la marcada o en la orden.

**Cambia**

- La ventana de la orden es nueva. Lo que antes era «Pasar a la marcada» es ahora «Hacer las marcadas», y vale para todas las telas a la vez.
- La hoja de la orden lleva las marcadas con sus capas de cada color, su largo y la tela que gastan.
- «Tela y permisos» vale para todas las marcadas de esa tela, y ahora también lleva el ancho.
- Las capas y el largo que tenías guardados para cada tipo de tela pasan a ser telas guardadas.

**Ten en cuenta**

- El largo de una marcada sin hacer es una estimación (≈). Al colocar sus piezas, se cambia por el de verdad.
- Los archivos guardados con esta versión no se abren con las anteriores. Los de antes se abren igual que siempre.

## [0.51.0]

Varios modelos en la misma tela: una chaqueta y su pantalón, por ejemplo, se cortan juntos en una sola marcada.

**Nuevo**

- **Otros modelos** (Marcada › Toda la marcada › Otros modelos): añade a la tela las piezas de otro patrón, con sus tallas y sus cantidades. Arriba ves la tela con cada modelo en su color, y cambia mientras escribes. Dices con qué tela tuya va cada tejido suyo, y si alguno no se corta aquí. En la bandeja salen separadas y con otro color, y todo lo demás funciona con las de todos: arrimar, colocar sola, compactar, repetir…
- **Traer una marcada ya hecha**: si el otro patrón ya tiene la suya, puede venir colocada detrás de la tuya. Hace falta que la tela sea igual de ancha.
- Va una copia del otro patrón dentro del tuyo. Si lo cambias en su archivo, «Volver a leer su archivo» trae los cambios sin mover lo colocado.
- **Líneas de guía**: de orillo a orillo, a lo largo o entre dos puntos. Las piezas paran en ellas al arrimarlas y al colocarse solas, y pueden llevar un texto, como el tono o las capas. Se ponen con un clic o escribiendo la medida, y se arrastran.
- **Medir** (tecla M): entre dos puntos de la tela, enganchándose a las esquinas y los bordes. Si eliges dos piezas, dice lo que hay entre ellas.
- **Dar la vuelta** a la marcada entera, de orillo a orillo, de punta a punta o media vuelta.
- **Hueco por lado**: más sitio solo a un lado de una pieza, o cortarla más grande, en bloque, para entretelarla o recortarla después.
- **Retocar**: hace un arreglo, como alargar, solo a una pieza de la marcada. El patrón no cambia.
- **La tela encoge** (Tela y permisos): escribes cuánto a lo largo y a lo ancho, y las piezas se cortan más grandes para que luego queden a su medida. Si da de sí, en negativo.
- **Qué se escribe en cada pieza** (Imprimir y plotter): nombre, talla, número de prenda, si es derecha o izquierda, modelo, categoría, descripción o un texto tuyo. Una categoría puede llevar menos cosas que las demás. En «Rótulos» eliges si en la pantalla se lee lo mismo.

**Cambia**

- **La barra de la marcada, en tres pestañas**: «Colocar», «Pieza elegida» y «Toda la marcada». Los botones que más se usan van en grande y todos llevan su nombre, también con la ventana estrecha. Las telas del modelo están siempre a la izquierda, con lo que mide cada marcada.
- «Guardar para el plotter» está dentro de «Imprimir y plotter».
- Al coger una pieza de la bandeja con las prendas alternas, ya sale con su media vuelta.
- El costo de un patrón que comparte marcada cuenta solo la tela que ocupan sus piezas.

**Ten en cuenta**

- Al poner una línea de guía, las piezas que la cruzan vuelven a la bandeja. Si después pones una encima a propósito, la línea la deja pasar.
- Los archivos guardados con esta versión no se abren con las anteriores. Los de antes se abren igual que siempre.

## [0.50.0]

Del patrón de papel a la pantalla: haces una foto con un folio al lado y las piezas salen a su tamaño real.

**Nuevo**

- **Digitalizar foto** (Archivo › Digitalizar foto): endereza la foto con el folio, encuentra las piezas y saca su contorno, con sus esquinas, sus rectas y sus curvas. También valen un A3 y el tamaño Carta.
- **Con dos fotos mide mejor**: si haces dos de las mismas piezas moviendo el folio, las medidas salen de las dos a la vez, y la foto que queda debajo se corrige con la otra.
- **La costura va por tu raya de lápiz**, si se ve en la foto: es más exacta que el borde, que se corta a tijera. El corte sale a su margen de la costura, y el margen se mide solo. Se puede cambiar en un lado o en todos.
- **Los puntos justos**: las rectas llevan dos y las curvas los menos posibles, puestos donde mejor la siguen. Un doblez del papel o un temblor de la tijera no añaden puntos.
- **Ves lo que vas a crear antes de crearlo**: las piezas aparecen sobre un tapete de corte con su corte, su costura y sus puntos, encima de la foto o solas. Al lado, la lista de sus lados numerados, con lo que mide el borde, lo que mide la costura y los puntos de cada uno.
- **Medida real**: si mides un lado con la cinta, escríbelo y toda la foto se ajusta a él.
- **Media pieza**: di qué lado va al doblez y la pieza entra como simétrica.
- **Hilo**: marca la flecha y la pieza se gira para dejarlo horizontal. Los piquetes cortados en el papel también salen.
- En cada lado puedes decir si es recto o curvo, y quitar o poner esquinas.
- Sin folio también se puede: con una medida que sepas entre dos puntos, o con un escaneo y su resolución.
- **Foto de fondo**: la foto queda debajo de sus piezas, a su tamaño, para calcar las pinzas y lo que haya dibujado dentro con las herramientas de siempre. Se esconde en Ver › Mostrar.

**Ten en cuenta**

- El papel tiene que estar plano y ser más claro que el suelo o la mesa. Un reflejo junto al borde puede dejar un bulto: la app lo quita y lo señala con un círculo naranja.
- Las pinzas y las líneas de dentro no se sacan solas: se calcan encima de la foto.
- La foto de fondo no se guarda con el patrón. Al cerrarlo, se quita.
- Las fotos no salen de tu ordenador.

## [0.49.0]

Piezas simétricas: dibujas media espalda o medio delantero y la otra mitad se hace sola. Y varios detalles que ahorran clics al dibujar.

**Nuevo**

- **Pieza simétrica** (Pieza › Pieza simétrica, antes «Desdoblar»): haz clic en la recta del borde que va al lomo y la otra mitad aparece en claro. Trabajas en la tuya y la otra cambia con ella, también en las demás tallas. En el lomo no hay costura, y puede llevar piquetes en las puntas.
- **Sale entera sin tener que acordarte**: al imprimir, en la marcada, en el costo, en la entretela y en el DXF. Antes, si no la desdoblabas a mano, salía media pieza sin avisar.
- Se puede **sacar entera** para cambiar solo un lado, o quedarse con la mitad. Una línea de dentro puede ir en un solo lado, como un bolsillo (Datos de la línea).
- Si un cambio torciera el lomo o pasara el borde al otro lado, no se hace y te dice por qué.
- Al abrir un DXF que trae media pieza con su línea de espejo, entra ya como simétrica.
- **Copiar pinza** (Confección › Cambiar pinzas): pone una igual en otro borde o en otra pieza, con su inclinación o al revés.
- **Taladros metidos hacia dentro de la pinza**, para que no se vean al coserla, y también en las patas.
- **Cambiar largo** puede alargar una línea hasta la que tiene delante, o hasta la que señales.
- **Recortar línea** puede recortar de una vez todo lo de dentro que se sale de la pieza.
- **Regla en los bordes** del dibujo, en centímetros, con el sitio del ratón marcado. Se quita en Ver.
- **Pegar a la rejilla** (Ver › Mostrar): los puntos caen en sus cruces. Cada cuánto va la rejilla se elige en Ajustes.

**Cambia**

- «Crear trazo» en lomo y «Doblar pieza» dejan la pieza simétrica en lugar de sacarla entera con los dos lados sueltos.
- La ficha de una pieza simétrica, su perímetro y sus medidas por talla son los de la pieza entera.
- Los archivos guardados con esta versión no se abren con las anteriores. Los de antes se abren igual que siempre.

## [0.48.0]

La manga base trazada sola a partir de la sisa, y mejores formas de ver, ordenar y comprobar las piezas.

**Nuevo**

- **Manga base** (Confección › Piezas que se cosen): haz clic en la sisa del delantero y en la de la espalda, y sale la manga a su medida, ya escalada. Puede ser normal, ajustada o plana. Pasa los piquetes de la sisa a la manga, pone el del hombro y la línea del codo, se apunta en el modelo para cortar dos, y dice cuánto mide la copa de más (el embebido). También puedes escribir las dos medidas sin tener el cuerpo dibujado.
- **Caminar contra varias** (Medir › Contorno): la manga camina por la sisa del delantero y sigue por la de la espalda sin juntarlas antes. En cada costura haces clic cerca de la punta por donde se empieza a coser. Se ve si casan los piquetes y cuánto sobra o falta, y puede igualar el final. Lo que se mete en los pliegues no cuenta.
- **Comparar con antes** (Medir › Revisar): guarda cómo está una pieza y, después de cambiarla, mira la de ahora encima de la de antes, con lo que ha cambiado cada línea, el contorno, la superficie y los piquetes. Se guarda con el patrón.
- **Separar piezas** (Ver › Piezas): las reparte en filas para que no se monten, sin girarlas.
- **Trabajar en estas** y **Ver solo estas**: las demás se ven en claro y no se dejan tocar, o no se ven. Un rótulo abajo lo recuerda y las devuelve.
- **Grupos**: las piezas de un grupo se mueven, giran y voltean juntas.
- **Ocultar líneas** que estorban, sin borrarlas.
- **Piquete doble** de una vez, y piquete a la vez en las piezas que se tocan: dos opciones nuevas de la herramienta Piquete.
- **Ver de cerca** la pieza elegida y verla a **tamaño real** en la pantalla.

**Cambia**

- El rectángulo de selección ya no elige líneas ni puntos que no se ven.

## [0.47.0]

Lo que mide la prenda, siempre a la vista, y trabajar en varias piezas a la vez: la sisa con la manga, tiras, volantes y entretelas.

**Nuevo**

- **Medidas de la prenda** (Medir › Medidas de la prenda): una tabla con nombre para cada medida («Pecho», «Largo de manga») y lo que mide en cada talla. Se toman una vez, con clics, y cambian solas cuando tocas el patrón. La ventana se queda abierta mientras trabajas y, al señalar una medida, la ves en el dibujo.
- **Comparar con lo que pide el cliente**: escribe su medida en cada talla y la tolerancia. La tabla dice en cuáles te pasas o te quedas corto, y cuánto. Se puede imprimir y guardar para Excel, y se guarda con el patrón.
- **Sisa y manga** (Confección › Varias piezas): eliges la sisa y la copa de la manga y se mueven las dos a la vez. Puedes marcar varios puntos en cada una y decir de cada uno hacia dónde va y cuánto, o que se quede quieto. A los de la copa que no digan cuánto les toca lo que haga falta para que crezca lo mismo que la sisa, así que siguen casando igual que antes. La copa se estira sin torcerse: sigue plana en las axilas y arriba, y recta en medio.
- **Curva en varias piezas**: una sisa o un escote hechos con varias piezas se retocan como una sola línea. Vale con las piezas juntas o separadas, y también si una está puesta en espejo.
- **Tira o volante** (Confección › Piezas que se cosen): haz clic en las costuras, de una o varias piezas, y sale la pieza a su medida en todas las tallas, con un piquete en cada unión. Sirve para vivos, cintas, puños y cuellos de punto, volantes para fruncir y volantes de capa.
- **Entretela**: sale de la pieza un poco metida por dentro del corte, o solo una franja a lo largo de las costuras que elijas. Lleva el mismo hilo y escalado, y va al tejido «Entretela» del modelo.

## [0.46.0]

El escalado de una vez: abrir un DXF con todas sus tallas, escalar una pieza entera y juntar las tallas que tengas dibujadas sueltas.

**Nuevo**

- **Importar un DXF con todas sus tallas**. Antes solo entraba la talla base. Ahora cada pieza sale ya escalada, tanto si el archivo trae un dibujo por talla como si trae la base con su tabla de reglas (un archivo .rul al lado, que se encuentra solo). Con tabla, las reglas pasan a tu biblioteca con su número.
- **Lo ves antes de abrirlo**: cada pieza con todas sus tallas superpuestas y, si algo no cuadra, un aviso que dice en qué pieza y en qué talla. Por ejemplo, si a una pieza le falta una talla o si un contorno no casa.
- **Escalado rápido** (Tallas › Escalado rápido): la pieza entera crece en proporción. Escribe cuánto gana de ancho y de alto en cada talla, en centímetros o en tanto por ciento, y elige qué sitio no se mueve. Al lado ves todas las tallas y lo que mide cada una.
- **Juntar tallas** (Tallas › Juntar tallas): si tienes la misma pieza dibujada suelta en la 38, la 40 y la 42, las convierte en una sola ya escalada. Propone ella qué pieza es cada talla, por el nombre o por el tamaño, y te avisa si alguna no casa. Las tallas que falten se calculan con las que haya.
- **Los taladros crecen**: en la herramienta Taladro puedes escribir cuánto se mueve en cada talla. Antes se quedaba en el mismo sitio en todas.
- **Exportar DXF con tabla de reglas**: la talla base y su .rul, además de las dos formas que ya había.
- Tres tablas de tallas más para empezar: caballero o señora 36 a 46, caballero 46 a 58 y niño 3 a 12.

**Cambia**

- Al importar un DXF, cada costura toma su propio margen (un bajo de 3 cm ya no sale con 1), las curvas entran con pocos puntos, los bolsillos conservan sus esquinas y también entran los textos y las formas de los piquetes.
- Si el DXF trae todas las piezas amontonadas en el mismo sitio, se reparten en la mesa.

**Por comprobar**

- El DXF y la tabla de reglas están hechos según la norma y probados con archivos nuestros, todavía no con uno salido de AccuMark.

## [0.45.0]

Largos dentro de una talla (corto, normal, largo) y tallas a medida para un cliente. Está en Tallas › Largos y a medida.

**Nuevo**

- **Arreglos**: dices una vez qué puntos se mueven al cambiar una medida, y cuánto cada uno. Por ejemplo, en «Largo de pierna» el bajo se mueve entero y la rodilla, la mitad. Se hace con un clic en cada punto o en una línea entera, y ves al momento cómo queda la pieza. Los puntos de en medio de una curva van detrás solos, y los piquetes también.
- **Un largo para todas las tallas**: escribe «L» y 5 cm, y salen 36 L, 38 L, 40 L… Para el corto, «C» y -5. Se ven en un cuadro, y lo que cambias vale para toda la fila o solo para una talla.
- **Tallas a medida**: pon el nombre del cliente, de qué talla sale y cuánto cambia cada medida. Si has puesto lo que mide cada talla, puedes escribir directamente lo que mide él.
- **Lo ves mientras lo cambias**: al lado sale la prenda en esa talla encima de la normal, con una flecha del color de cada arreglo que dice qué se mueve y cuánto.
- **Valen como las demás tallas**: en la orden, la marcada, el plotter, el DXF, el costo y «Medir por tallas». La hoja de la orden dice qué arreglos lleva cada una.
- Si giras o copias una pieza, sus arreglos giran con ella.

**Cambia**

- Al añadir, quitar o renombrar tallas, la marcada y la orden van detrás: cada pieza colocada sigue siendo de su talla. Antes, al quitar una talla de en medio, las piezas ya colocadas pasaban a ser de la siguiente.

## [0.44.0]

La marcada se coloca sola. Está en Marcada › Colocar sola (tecla A).

**Nuevo**

- **Colocar sola**: le dices cuánto tiempo busca (10 segundos, 1 minuto, 5 minutos o los que escribas) y prueba miles de maneras de encajar las piezas. Mientras busca ves la mejor que lleva, con su largo y la tela que aprovecha. Puedes pararla cuando quieras. La tuya no cambia hasta que pulses «Usar esta marcada», y se puede deshacer.
- **No se salta nada** de lo que hayas puesto en «Tela y permisos»: tendido, sentido de las prendas, permisos de cada pieza, separación, orillo, rayas y cuadros, y zonas malas. Las piezas unidas van juntas.
- **Todas o solo las de la bandeja**: puedes colocar tú las grandes y que ella rellene los huecos con las demás.
- **Al doblez** las piezas que tienen lomo, si la tela va doblada o es tubular.
- Si la que ya tenías es mejor que la que ha encontrado, te lo dice.
- **Compactar**: arrima todas las piezas, o las elegidas, mientras la marcada se acorte. No las gira ni las cambia de orden.

**Arreglado**

- Una media pieza puesta en el doblez y girada media vuelta se iba contra los orillos. Ahora sigue en el doblez.
- «Repetir la marcada» ponía la segunda encima de las zonas malas. Ahora las salta.

## [0.43.0]

La marcada: cómo se tiende la tela, qué se le permite a cada pieza, y rayas y cuadros que casan. Está en Marcada › Tela y permisos.

**Nuevo**

- **Cómo se tiende la tela**: abierta, enfrentada (una hoja del derecho y otra del revés), doblada a lo largo o tubular. Con la tela en dos hojas, de cada pieza colocada salen dos, y la bandeja pide solo las que hacen falta. Si una pieza no es igual por los dos lados y no lleva pareja, te avisa de que así se tira una.
- **Media pieza en el doblez** (tecla D). La pieza tiene que tener su línea de lomo. Al arrimarla, no se separa del doblez.
- **Hacia dónde van las prendas**: todas igual, una sí y otra no, o cada talla en un sentido.
- **Permisos de cada pieza**: si puede dar media vuelta, voltearse, cuánto se inclina y el hueco que necesita alrededor. Lo que no pongas va como la tela.
- **Rayas y cuadros**: escribe cada cuánto se repiten y se ven dibujados en la tela. Las piezas con línea de casado caen en su raya al arrimarlas, y si alguna no casa sale en rojo.
- **Casar unas piezas con otras**: en Línea de casado eliges si casa con la raya de la tela o con las líneas del mismo número de otras piezas de la prenda.
- **Partir una pieza** en dos para aprovechar un hueco, con su costura. Puedes hacer clic en el dibujo, o escribir la medida o el tanto por ciento. «Juntar partes» la deja como estaba.
- **Alinear** varias piezas por arriba, abajo, izquierda o derecha, con la primera que elegiste.
- **Dejar una medida exacta al arrimar**. Con un número negativo, las piezas se montan esa medida.
- **Elegir las de la derecha** de una pieza, para moverlas juntas y abrir un hueco.
- **Repetir la marcada** detrás de la que ya hay, con el doble de prendas.
- En Plotter, **las rayas de la tela** se pueden dibujar o no.

**Cambia**

- Los ajustes de la marcada estaban en el panel de la derecha. Ahora tienen su ventana, con un dibujo de cómo queda la tela, y en el panel queda un resumen.
- «Bajar todas» rodea las zonas malas. Antes empezaba detrás de la última y dejaba vacía la tela de antes.
- Si la ventana es estrecha, los nombres de los botones se quitan poco a poco, y no por grupos enteros.

Los proyectos de antes se abren igual. Las marcadas en tubular siguen pidiendo las mismas piezas que pedían.

## [0.42.0]

La marcada, con su propia barra y las formas de colocar de AccuMark.

**Nuevo**

- **Una marcada por tejido.** Antes el proyecto solo guardaba una, y al hacer la del forro se perdía la de la tela principal. Ahora hay una pestaña por tejido del modelo, con su largo. Cada una sabe qué piezas le tocan.
- **Su propia barra.** Al entrar en Marcada, el menú de dibujar deja su sitio a lo que sirve para colocar piezas.
- **Arrimar hacia cualquier lado**: arriba, abajo, izquierda, derecha y en diagonal, con el teclado numérico (el 7 hacia arriba a la izquierda, el 8 hacia arriba…) o con los botones. En diagonal, al tocar otra pieza resbala hasta donde puede. El 5 la centra en su hueco.
- **Si sueltas una pieza un poco encima de otra**, al arrimar sale justo hasta tocarla.
- **Mover poco a poco** con las flechas. Tú dices cuánto; con Mayús, diez veces más.
- **Girar** 90°, o inclinar los grados que escribas. En los ajustes pones cuánto se puede inclinar como mucho en esa tela. De entrada es 0, para que el hilo vaya siempre a lo largo.
- **Saltar los límites**: si hace falta girar o voltear aunque los ajustes digan que no. La pieza queda en rojo, para que se vea.
- **Elegir varias** con un rectángulo o con Mayús y clic, y moverlas, girarlas o arrimarlas a la vez.
- **Unir piezas**, para que se muevan y giren como una sola.
- **Bajar una prenda** entera, o todo lo que queda en la bandeja, de una vez.
- **Copiar otra marcada**, de este patrón o de otro, aunque sean otras tallas: cada pieza va donde estaba la que se llama igual o es de su misma categoría.
- **Zonas malas**: marca el trozo de tela con una tara, con el ratón o escribiendo sus medidas, y las piezas lo respetan al arrimar.

**Cambia**

- Una pieza colocada se elige con un clic y se mueve arrastrándola. Antes el clic ya la cogía.
- La bandeja enseña cada pieza con su dibujo y el color de su talla.
- En la marcada, las teclas + y − del teclado numérico inclinan y el 0 gira, como en AccuMark. Para acercar, la rueda o las otras + y −.
- El costo usa la marcada de cada tejido, no solo una.
- Con las tallas y piezas del modelo cambiadas, la marcada va detrás sin tener que volver a escribirlas.

Los proyectos de antes se abren igual: su marcada pasa a la pestaña del tejido de sus piezas.

## [0.41.0]

Imprimir y plotter, en una ventana nueva que enseña el papel antes de gastarlo. Está en Archivo › Imprimir (Ctrl+P) y Archivo › Plotter.

**Nuevo**

- **El papel, a la vista.** El rollo sale de su bobina con la línea por donde se corta, y las hojas van numeradas con la franja por la que se pegan. Con reglas, cada talla de su color (solo en pantalla: se imprime en negro) y qué parte del papel aprovechas. Con el ratón encima de una pieza ves cuánto ocupa.
- **Las tallas que quieras.** Antes el patrón solo salía en la talla base. Ahora cada talla tiene su botón: enciendes las que quieras, o de una vez todas, solo la base o aquellas donde cambia el escalado.
- **Una encima de otra**: un dibujo por pieza con todas sus tallas, y si quieres, con cada punto unido al mismo de las demás. Si has apilado las tallas en un punto, salen así.
- **Las piezas que quieras**, no siempre todas. Se eligen por su dibujo.
- **Se colocan solas en el papel** para gastar menos: pones el ancho del rollo y la separación, y te dice cuánto papel es. También pueden ir como están en la mesa. Si una pieza no cabe de ancho, lo avisa.
- **Hojas para pegar**: A4, A3, A2, A1, A0 o Carta, en vertical u horizontal. Busca la colocación que gasta menos hojas y no saca las que irían en blanco.
- **Elegir qué se dibuja**: costura, líneas de dentro, hilo, piquetes, taladros, tus textos, nombres de los puntos y reglas de escalado.
- **Elegir qué se escribe**: nombre, talla, cuántas se cortan, modelo, categoría, área y contorno, y fecha. En el centro o junto al hilo.
- **Agrandar o reducir**, de 1 a 500 %, igual o distinto a lo largo y a lo alto.
- **Marcada con piquetes, taladros, hilo y líneas de dentro**, en la pantalla y en el papel. Antes solo salía el borde de cada pieza.
- **Datos al pie de la marcada**: código, orden, modelo, tallas y cantidades, piezas, ancho, largo, aprovechamiento y fecha.

La ventana recuerda lo último que elegiste.

**Cambia**

- Al imprimir en hojas, los 10 cm para comprobar el tamaño van marcados al pie de cada hoja. El cuadro de antes caía encima del dibujo.
- En el archivo del plotter la costura va a trazos, para no confundirla con el corte.

**Arreglado**

- El texto «{talla}» de una pieza escribía siempre la talla base.
- En el archivo del plotter los nombres salían corridos hacia la derecha, y el rótulo de la marcada quedaba fuera del papel.

## [0.40.0]

Cuánta tela gasta el modelo y cuánto cuesta cada prenda. Está en Tallas › Modelo y orden › Costo.

**Nuevo**

- **Costo**: arriba, lo que cuesta cada prenda y de qué se compone. Debajo, por cada tejido (principal, forro, entretela…), la tela que gasta, la parte que acaba en piezas y la que se tira, y lo que cuesta con su precio por metro. Se calcula mientras escribes.
- **Con la marcada hecha, el dato es el de verdad**: su largo por las capas que pide la orden. Si la última capa no se llena, se gasta igual, y lo dice.
- **Sin marcada, se estima** con el aprovechamiento que escribas, o con el 80 %. Al guardar, el aprovechamiento de la marcada se queda con su tejido y sirve para estimarlo cuando marques otro.
- **Tela de más**: un tanto por ciento para puntas, taras o pruebas.
- **Otros gastos de cada prenda**: botones, hilo, corte, confección o los que quieras. Se suman a la tela para dar el total por prenda y el de todas.
- **Tela de una prenda en cada talla.**
- **Hoja de costo** para imprimir o guardar en PDF.

Las prendas son las de la orden de producción; sin orden, las de la marcada.

**Cambia**

- **Mis patrones** enseña cada patrón con su dibujo. El buscador va arriba, y a la derecha sale la ficha del elegido con sus piezas dibujadas. Si prefieres la lista de antes, hay un botón para verlos así.

**Arreglado**

- **Marcada: piezas rectas que se montan.** Si dos piezas con lados rectos estaban alineadas y una pisaba a la otra, no lo avisaba, y al arrimarlas se podía meter una debajo de otra. Pasaba con cinturillas, tiras y bolsillos. Si tienes una marcada hecha con piezas así, ábrela y mira si ahora marca alguna en rojo.
- **Botón principal de las ventanas**: al pasar el ratón por encima se quedaba blanco. Ahora conserva su color.

## [0.39.0]

Tus patrones ordenados en carpetas, con buscador. Está en Archivo › Mis patrones (Ctrl+Mayús+O).

**Nuevo**

- **Mis patrones** enseña todos los proyectos de la carpeta que elijas y de las de dentro. Puedes ordenarlos como quieras, por ejemplo: temporada › cliente o marca › modelo. No mueve ni cambia ningún archivo.
- **Buscar** por el nombre del proyecto, la referencia, la descripción o la carpeta, y también por el nombre, la categoría o la descripción de sus piezas. Da igual con mayúsculas o tildes. Con «*» vale cualquier texto y con «?» una letra: «cam*», «3??».
- **Ver antes de abrir**: al elegir un proyecto sale su dibujo y la lista de sus piezas. Las que coinciden con lo que buscas salen marcadas.
- **Traer piezas**: copia las piezas marcadas al proyecto que tienes abierto, sin cambiar el otro. Se puede poner el nombre del modelo delante del de cada pieza: «313 Delantero».
- **Carpeta nueva** y **Guardar aquí el de ahora**, desde la misma ventana.
- «Abrir» y «Guardar como» empiezan en esa carpeta cuando el proyecto aún no está guardado.

La categoría y la descripción de cada pieza se escriben en «Datos de la pieza», como hasta ahora.

**Arreglado**

- **Pegar una pieza de un proyecto con otras tallas**: el proyecto se guardaba, pero después no se podía abrir. Ahora la pieza llega en la talla base de aquí y con los saltos de las tallas que se llaman igual.

## [0.38.0]

Plegar una pieza como si fuera papel, para comprobarla.

**Nuevo**, en Pieza › Plegar para ver. La pieza se ve doblada, con la parte plegada encima y el doblez marcado, pero no cambia: se corta, se imprime y se marca siempre entera.

- **Plegar por una línea**: por una línea de dentro o por el hilo. Se alarga sola hasta el borde, y eliges el lado que se pliega.
- **Plegar línea con línea**: una línea queda encima de otra, para ver si casan. Por ejemplo, la raya de una pierna.
- **Plegar punto con punto**: el primero se queda quieto y el segundo va encima.
- **Plegar por dos puntos** del borde: por ejemplo, la vuelta de un puño.
- **Plegar una pinza**: la pieza se ve con la pinza ya cosida, para comprobar las patas y cómo queda el borde.
- **Plegar un pliegue**: uno o dos a la vez, para ver si la tela de dentro es la justa.
- **Desplegar** la extiende sin dejar nada. **Desplegar con línea** deja dibujado el doblez dentro de la pieza.

Con la pieza plegada:

- **Medir** coge los puntos de la parte plegada donde se ven.
- Donde estaba la parte plegada queda un dibujo muy claro. Ahí se pueden seguir cambiando sus líneas y puntos, y el plegado se pone al día.
- Se ve plegada en todas las tallas, se mueve y se gira con su doblez, y se guarda así en el proyecto.

## [0.37.2]

Más rápido, y repaso de todas las herramientas.

**Rendimiento** (medido con un proyecto de 24 piezas con curvas y cinco tallas):

- **Mover el ratón** ya no vuelve a pintar todo el patrón: solo lo que sigue al ratón. Es unas 20 veces más rápido, con cualquier herramienta y también con todas las tallas a la vista.
- **Hacer un cambio** (mover una pieza, deshacer, poner una regla) solo vuelve a calcular lo que cambia, no el proyecto entero.
- **Acercar, alejar y desplazar**: las curvas vistas de lejos se pintan sin los puntos que no se notan.
- **Cambiar de herramienta** y la copia de seguridad automática ya no esperan al disco.
- La primera vez que se usa cada herramienta tarda menos: el programa va ya preparado.

**Arreglado**

- **Los piquetes caen en su sitio en todas las tallas.** Antes se quedaban a la misma distancia del principio de la línea, y las dos piezas de una costura podían dejar de casar en las demás tallas. Ahora crecen con la línea. Los que tienen «Distancia fija» siguen como estaban.
- **Al alargar, mover o cambiar la forma de una línea, sus piquetes se quedan donde estaban**; antes algunos se corrían.
- **Cortar pieza** por una línea que va por encima del borde: podía dejar un proyecto que después no se abría. Ahora avisa, y esos proyectos se abren.
- **Extraer pieza** en una pieza que nada parte por dentro daba un error. Ahora lo explica.
- **Pliegue hasta un punto**: ya se puede con el borde de enfrente en cuesta, como un hombro.
- **Pliegue solo marcado**: respeta «el otro lado», sus líneas llegan al borde y crecen con él en las tallas.
- **Casar bordes** de distinto largo: coinciden por la punta más cercana a donde haces clic.
- **Mantener ángulo**: si en esa dirección no se puede, lo dice en vez de poner una regla que deforma las tallas.

## [0.37.1]

Repaso de todas las pinzas, y textos que se entiendan sin explicarlos. Incluye lo de la 0.37.0.

**Arreglado**

- **La pinza mide lo mismo en todas las tallas.** Antes, al escalar, en las tallas grandes se hacía más ancha y en las pequeñas más estrecha. Las pinzas que ya tengas hechas no cambian solas: para arreglar una, quítala y vuelve a hacerla.
- **Al trasladar, repartir, juntar o cortar y abrir**, cada talla gira alrededor de su propia punta, así la tela y el contorno cuadran en todas.
- **Una pinza con una pata más larga que otra** ya se puede trasladar entera, juntar o cerrar: antes se igualan sus patas, y te avisa.
- Un ancho mal escrito en «Varias pinzas iguales» o «Pinza de doble punta» ya no da un error raro.
- Las herramientas de pinzas ya no eligen pinzas de piezas guardadas que no se ven.

**Cambia**

- **Pinza**: sale recta hacia dentro, a escuadra con el borde. Si la quieres siguiendo el hilo o torcida, se elige en «Hacia dónde apunta». El ancho se puede dejar para el final: con el ratón, o escrito y «Aplicar».
- **Ajustar pinza**: haz clic en la punta y muévela con el ratón para cambiar el largo.
- **Quitar pinza** (antes «Anular pinza»): puede quitarla sin más, y el borde vuelve a ser una sola línea, o quitar su ancho en la esquina. Enseña cómo queda antes de hacer clic.
- **Pinza de doble punta**: los dos largos también con el ratón, y puede ir al hilo, en vertical o en horizontal.
- **Varias pinzas iguales** (antes «Pinzas de refrenado»): enseña las pinzas antes de hacerlas.
- **Pinza desde marcas**: cómo quedan las dos patas se elige en una lista.
- **Textos**: fuera «como el libro», «paso 1», «boca», «ápice» y parecidos. Ahora siempre es el **ancho**, el **largo**, la **punta** y las **patas** de la pinza.

## [0.37.0]

Información: los datos de cada punto, línea y pieza, y pasar de uno a otro sin cerrar nada.

**Nuevas** (Medir › Información, o botón derecho sobre lo elegido › Ver y cambiar sus datos):

- **Datos del punto**: nombre, número de punto, regla de escalado, esquina o curva, piquete con su inclinación, y atributos (las letras que dicen cómo se escala o se corta ahí).
- **Datos de la línea**: nombre, etiqueta de las líneas de dentro, margen de costura y si es la del lomo.
- **Datos de la pieza**: nombre, categoría y descripción. También enseña sus tallas, sus puntos y las reglas que usa.
- **Flechas y «Seguimiento»** en los tres: las flechas pasan al anterior o al siguiente, en el sentido del reloj, y guardan lo que hayas cambiado. «Seguimiento» va pasando solo, a la velocidad que elijas, hasta que lo pares.
- **Filtros**: pasar solo por los puntos escalados, las puntas de línea, los de en medio, los piquetes o los sueltos; o solo por las líneas del contorno o las de dentro.
- Al pasar el ratón por una línea o una pieza se ven sus datos junto al cursor.
- **Copiar números**: los números de punto de una pieza a otra, uno o todos.
- **Datos en el dibujo**: números, reglas, piquetes, atributos, nombres y etiquetas escritos sobre el patrón, también con las demás herramientas.

Los números, atributos, etiquetas, categoría y descripción se guardan en el proyecto y van con la pieza al copiarla y pegarla. Los atributos de punto de momento solo se guardan y se ven: no cambian el escalado ni el corte. Un proyecto guardado con esta versión no se abre en las anteriores.

## [0.36.0]

Medir y escalado: reglas que se calculan solas y las tallas bajo control.

**Reglas automáticas** (Tallas › Reglas automáticas). Todas enseñan cómo quedarían las tallas antes de hacer clic:

- **Igualar largo**: una línea crece en cada talla lo mismo que aquella con la que se cose, o que la suma de varias.
- **Mantener ángulo**: el del propio punto, o el de la esquina de al lado.
- **Paralela en tallas**: la línea queda paralela a la de la talla base.
- **Distancia fija**: un punto, o un piquete, a la misma distancia de la punta de su línea en todas las tallas.
- **Hasta el contorno**: la punta de una línea de dentro llega al borde de la pieza en todas las tallas.
- **Por desplazamiento**: dices cuánto salen los dos bordes de una esquina, en vez de cuánto se mueve el punto.

**Reglas**

- **Copiar regla**: entera, solo lo horizontal, solo lo vertical, o todas las de una pieza a otra.
- **Girar regla**: cambia el signo en horizontal o en vertical, o la gira 90°.
- **Punto escalado**: da escalado a un punto de la línea, o lo crea, sin cambiar la forma en ninguna talla.
- **Guardar reglas**: pasa a la biblioteca, con número, las de un punto o las de una pieza.
- **Reglas… › Asignar tabla**: abre una tabla de reglas exportada de otro proyecto con las mismas tallas.

**Tallas**

- **Qué tallas se ven**: todas, solo donde cambia el salto, de una a otra o una sola; y apiladas en el punto que elijas.
- **Medir por tallas**: tabla con el largo de unas líneas en cada talla y la diferencia con otras. Se guarda para Excel.
- **Cambiar la talla base** ya no cambia la forma de las tallas (se puede elegir en la ventana).
- **Corregido**: al añadir una talla por delante o en medio, los saltos de las demás se descolocaban.

**Medir**

- **Medir ángulo** entre dos líneas.
- **Entre líneas**: además de lo más corto, en vertical, en horizontal o según el hilo, moviendo la medida por la línea. Puede dejar la cota dibujada.

**Colocar y girar** funciona como en AccuMark: primero la pieza que se queda quieta; eliges el punto desde el que se mide; y al girar con el ratón se ven el ángulo y la distancia.

La pestaña «Medir y tallas» son ahora dos, «Medir» y «Tallas». La lista de colores de las tallas está abajo a la izquierda. Un proyecto guardado con esta versión no se abre en las anteriores.

## [0.35.0]

Colocar piezas: moverlas, girarlas, voltearlas y caminarlas con las opciones del oficio.

Nuevas (Pieza › Colocar):

- **Posiciones guardadas**: guarda con un nombre cómo están colocadas las piezas y vuelve a ponerlas así cuando quieras. Todas, o solo las que elijas.
- **Anclar pieza**: la pieza no se mueve, ni se gira, ni se voltea hasta que la sueltes. Se ve con un ancla.

Mejoras:

- **Mover pieza**: además de libre o por medidas, un punto suyo contra otro punto, o un punto suyo a la rejilla o a unas coordenadas. Puede mover varias a la vez y girarlas después alrededor de ese punto.
- **Girar pieza**: alrededor de su centro o del punto que elijas; por ángulo, por distancia, a pasos fijos (15, 30, 45, 90 o 180°) o hasta dejar un punto en horizontal o en vertical. Una o varias.
- **Invertir pieza**: también sobre una de sus líneas.
- **Colocar y girar**: en cualquier sitio de la línea, no solo en las puntas, y con el ángulo o la distancia que escribas, con el ratón, o dejando su línea horizontal o vertical.
- **Realinear hilo**: puede dejar la pieza como estaba al crearla, deshaciendo sus giros y volteos.
- **Caminar pieza**: enseña a la vez el recorrido y lo que hay al principio y al final de la línea, y también se pueden escribir. Pone piquetes en una pieza, en la otra o en las dos, y puede caminar por el otro lado.
- Un proyecto guardado con esta versión no se abre en las anteriores. En los proyectos de antes, «como estaba al crearla» cuenta desde que se abren en esta versión.

## [0.34.0]

Piezas: crearlas, partirlas, juntarlas y cambiarlas, con las opciones del oficio.

Nuevas:

- **Pieza por medidas** (Dibujar › Pieza): una falda de capa (un cuarto) con su cintura y su largo, o un cuello con su ancho, su escote y su giro.
- **Vista**: saca como pieza nueva la parte que queda a un lado de una línea. La original no cambia.
- **Extraer pieza**: haz clic en las zonas que quieras, entre las líneas de dentro, y salen juntas como una pieza nueva.
- **Doblar pieza** (Pieza): por una línea o casando dos puntos, y se queda una mitad. Puede pasar a ella las líneas de la otra, sacarla entera e igual por los dos lados, o quitar el lomo.
- **Encoger o estirar**: a lo ancho y a lo alto, en % o en cm, por lo que mengua la tela. La pieza lo recuerda y puede volver a su tamaño.

Mejoras:

- **Cortar pieza**: por una línea que ya está (se alarga sola hasta el borde), una marcada con clics, de un punto a otro, horizontal, vertical o en diagonal. Con nombre para cada parte, su margen en el corte y conservando la original si se quiere. Las líneas de dentro que cruza el corte se parten también.
- **Unir piezas**: por el lado que elijas en cada una, aunque estén separadas o los lados midan distinto. Con nombre, conservando las originales y con o sin la línea de unión.
- **Crear pieza**: pide el nombre y puede añadirla al modelo.
- El recuadro de valores junto al ratón ya no se abre en las herramientas que no lo usan.
- Un proyecto guardado con esta versión no se abre en las anteriores.

## [0.33.0]

Menú de arriba nuevo, y pliegues y holgura con los datos del oficio.

**Menú de arriba**

- 6 pestañas en vez de 13 (Dibujar, Modificar, Pieza, Confección, Medir y tallas, Ver), con los botones en tres filas para ver muchas más herramientas a la vez.
- Con la ventana estrecha, los grupos que no caben se pliegan en un botón que los abre debajo. Ya no hay que desplazar la franja.
- **Otra forma, en Ajustes › Interfaz › Menú de arriba**: menús por temas (Punto, Línea, Pieza, Pinza…) que se despliegan al pasar el ratón o con un clic. Debajo, una fila con las últimas herramientas usadas.
- El buscador, los atajos y «Personalizar barra» dicen dónde está cada herramienta en el menú que uses.

**Nuevas herramientas** (Confección › Pliegues y holgura)

- **Cortar y abrir**: corta la pieza y la abre igual en las dos puntas, girando en una o distinto en cada una. Con uno o varios cortes, en una pieza o en todas las que cruce el corte, hacia un lado o hacia los dos.
- **Holgura en línea**: alarga o acorta una línea del contorno (por ejemplo, el bajo) repartiéndolo por igual; la de enfrente no cambia de largo. Entera o desde un punto.

**Mejoras**

- **Pliegue**: varios iguales de una vez, con su distancia; sobre una línea de dentro ya dibujada; eligiendo hacia qué lado se abre la pieza; y el sitio también con Ini y Fin.

## [0.32.0]

Pinzas, con las mismas operaciones y los mismos datos que en el oficio. En Confección hay un grupo nuevo: **Cambiar pinzas**.

Nuevas:

- **Repartir pinza**: la divide en otras a lo largo de su misma línea, sin girar la pieza. Una o varias de una vez, en cm o en %.
- **Juntar pinzas**: cierra una y pasa su ancho a otra, en la misma línea o en otra girando (por ejemplo, la de pecho con la de talle).
- **Pinza con holgura**: corta la pieza hasta otro borde y la abre, así la pinza no le quita tela. El ancho, en cm, en grados o con el ratón.
- **Igualar patas**: clic en la punta, las dos al largo medio; clic en una pata, la otra se iguala a ella.
- **Cerrar o abrir pinza**: la pinza queda dibujada por dentro y el borde lleva su pico, con línea de doblez, taladro y piquetes si se quieren. Otro clic la abre.

Mejoras:

- **Trasladar pinza**: se puede elegir el punto de giro, la línea que no se mueve y dónde queda la punta. Lo que hay dentro de la parte que gira va con ella.
- **Ajustar pinza**: la boca también en ± %, moviendo las dos patas o solo una, y cortando hasta otro borde para que la pieza gane o pierda holgura.
- **Pinza**: su sitio en la línea también se puede escribir con Ini y Fin.
- El taladro y los piquetes siguen a la pinza cuando cambia de largo o de boca.
- Al trasladar una parte, cada pinza tiene su propia punta: cambiar una ya no toca la otra.

Cambios:

- En Trasladar pinza, un número sin % son centímetros: para la mitad hay que escribir «50 %».
- «Crear pinza» se llama ahora **Pinza desde marcas**.

## [0.31.0]

Costuras y esquinas, con los tipos del oficio. Pestaña nueva: **Costuras** (Margen, Esquinas y Contorno).

- **Esquina del margen**: la forma que tiene el margen en cada esquina. En una esquina o en todas las de la pieza, con vista previa.
  - **Biselada**: recta de la prolongación de una costura a la de la otra.
  - **Inglete**: recta por la mitad del ángulo; se dice el margen que queda.
  - **Doble inglete**: se dice cuánto se recorta de cada lado.
  - **Pestaña** y **Prolongación en punta**: un trozo que sigue a la línea, del largo que se diga.
  - **Espejo**: al doblar el margen por la línea, casa con el lado. **Vuelta**: lo mismo en las dos puntas (bajos de manga o pantalón).
  - **Marco**: al doblar los dos márgenes se juntan como las esquinas de un cuadro.
  - **Escalón** a escuadra o por la mitad, donde cambia el margen.
  - **Cuadrada**: el margen acaba a escuadra con la línea.
  - **Casar con otra pieza**, normal o cuadrada: los dos cortes coinciden al coser, y si cambia la primera pieza, la otra la sigue.
- **Piquetes en las esquinas**: a escuadra desde la esquina o en la prolongación de la costura, con su número de la tabla. Salen en el lienzo, en el plotter y en el DXF.
- **Margen en cuña**: de una medida en una punta de la línea a otra en la otra punta (en Margen de costura).
- **Margen en un tramo**: el tramo también se puede escribir con Ini y Fin.
- **Tabla de costuras**: un margen para cada nombre de línea (BAJO, COSTADO…), que se pone de una vez en todas las piezas.
- **Cambiar costura y corte**: si lo dibujado era el corte, saca la costura por dentro. Al revés, el dibujo pasa a ser el corte y la costura queda como línea de dentro.
- **Ver margen**: ocultarlo, quitar o poner las esquinas especiales sin perderlas, o quitar el margen.
- La ficha de la pieza dice qué esquinas especiales y cuántos márgenes en cuña tiene.
- Un proyecto guardado con esta versión no se abre en las anteriores.

## [0.30.0]

Líneas, con las mismas herramientas y los mismos datos que en el oficio. Pestaña nueva: **Líneas** (Dibujar, Contorno, Forma y Nombres).

Nuevas:

- **Cambiar contorno**: una línea de dentro pasa a ser el contorno. Si no llega, se alarga; si se pasa, se recorta. La vieja se borra o se queda dentro.
- **Redondear esquina**: cambia una esquina por un arco del radio que quieras.
- **Recortar línea**: quita el trozo que se sale de la pieza.
- **Fijar y girar**: lleva un punto de una línea sobre otro punto y la gira ahí.
- **Paralela desigual**: cada punto se desplaza lo suyo (positivo hacia fuera, negativo hacia dentro).
- **Empalme**: copia el final de una línea y lo abre desde el punto donde empalma.
- **Tangente**: desde un punto de la curva o desde un punto de fuera.
- **Círculo**: por el centro, por dos puntos y el centro, por tres puntos, o tangente a una o a dos líneas. Por radio o por contorno, como línea interna o como pieza nueva, y con el centro sin marcar, con taladro o con X.
- **Suavizar** y **Aplanar**: la línea entera o un tramo entre dos chinchetas.
- **Nombre de línea** (hasta 10 letras) y **Copiar nombres**, de una línea a otra o de todo el contorno de una pieza a otra.

Mejoradas:

- **Paralela**: puede llegar hasta las líneas vecinas o reemplazar la original.
- **Perpendicular**: también desde un punto de fuera y desde la mitad entre dos puntos; hacia un lado o hacia los dos.
- **Copiar línea**: número de copias.
- **Mover línea** y **Mover paralelo**: dos líneas a la vez. Mover línea, además, hasta topar con otra y con ancla (las vecinas acompañan y ella conserva su largo).
- **Girar línea**: sobre cualquier punto, por ángulo o por distancia, o hasta topar con otra.
- **Hacer paralela**: también al eje X o al eje Y, y desplazándola de paso.
- **Línea espejo**: la copia lleva las reglas de escalado, reflejadas.
- Un proyecto guardado con esta versión no se abre en las anteriores.

## [0.29.0]

Puntos y piquetes, con los mismos datos que en el oficio. Pestaña nueva: **Marcas** (Piquetes, Taladros, Puntos y Texto).

- **Tabla de piquetes**: cada número tiene su forma y sus medidas (ancho en el borde, ancho por dentro y profundidad; negativa, hacia fuera). De serie: 1 Recto, 2 T, 3 V, 4 Cuadrado, 5 V inclinada a la izquierda, 6 V inclinada a la derecha y 7 U, todas de 0,5 cm. Se cambian, se añaden hasta 99 y se pueden dejar para los proyectos nuevos.
- **Piquete**: se elige el número, la inclinación (Ang) y el sitio, con un clic o con Ini, Fin o un porcentaje. Se ve con su forma en el lienzo y en el plotter. Clic en uno que ya está le pone el número elegido; Mayús+clic lo quita.
- **Piquete en cruce**: donde una línea corta el contorno, o lo cortaría si se alargara. Si la línea se mueve, el piquete la sigue.
- **Repartir en línea**: piquetes, marcas X, taladros o puntos en un tramo de una línea, por cantidad o cada cierta distancia. Dos chinchetas marcan el tramo y se elige qué extremos cuentan.
- **Fila de taladros**: del primero al último, por cantidad o por distancia.
- **Marcar punto X**: una referencia que se ve siempre, sobre una línea o en cualquier sitio.
- **Punto** dentro de una pieza pone un taladro (se puede desmarcar).
- **Mover punto**: libre, por la línea (con Ini, Fin o Dist), en horizontal o en vertical. «Suave» hace que la curva acompañe al punto. «Mover juntos los extremos unidos» viene marcada.
- Los proyectos anteriores se abren igual, y sus piquetes salen como Recto. Un proyecto guardado con esta versión no se abre en las anteriores.
- En DXF se guarda dónde va cada piquete, no su forma, y las marcas X no se exportan.

## [0.28.0]

Caja de datos común y menú del botón derecho: la base para que cada herramienta pida lo mismo que en el oficio.

- **Caja de datos común**: todas las herramientas con valores usan la misma, con seis campos fijos: **Ini, Fin, Dist, X, Y y Ang**. En gris los que no sirven en esa herramienta. Encima, qué toca hacer y las opciones; debajo, Cursor | Valor y Aceptar, Cancelar y Aplicar. Es la misma en el panel derecho y en el recuadro que sale junto al cursor con los dos botones del ratón.
- **Ini y Fin**: en Punto en línea, Añadir punto y Cortar línea se mide desde el inicio o desde el final de la línea. Al escribir uno, el otro enseña lo que falta. Una flecha marca desde dónde se mide.
- **Cursor | Valor**: en Cursor mandan los clics y los campos enseñan en directo lo que mide el ratón (en Punto, Punto en línea, Cortar línea, Línea, Rectángulo, Mover pieza y Girar pieza). En Valor manda lo escrito, y un clic en una línea la deja elegida para escribir la medida. Escribir una medida pasa solo a Valor; pasar a Cursor vacía las medidas.
- **Botón derecho**: abre un menú (antes terminaba el dibujo; ahora eso es «Aceptar», Intro o doble clic). Para situar el siguiente punto: punto medio, dividir en partes iguales, marcas cada cierta distancia, cruce de dos líneas, por la perpendicular, por la tangente y a una distancia de un punto o piquete. Con Seleccionar: deshacer, rehacer, enviar pieza al menú, quitar pieza, borrar, seleccionar todo y ajustes.
- **Línea**: cada punto se puede dar con Dist y Ang, con X e Y desde el anterior, o con Ini o Fin sobre otra línea. Con «Seguir dibujando tramos» se encadenan tramos rectos y curvos; el botón derecho ofrece recta, curva, horizontal, vertical, perpendicular al último, seguir el último, borrar el último punto, cerrar y terminar.
- **Rectángulo**: con dos de las tres medidas (ancho, alto o diagonal).
- La guía de encima del lienzo pone la leyenda del ratón debajo del paso.

## [0.27.0]

Arreglos de lo visto el 19 de diciembre.

- **Pinza en un borde curvo**: ya no deja puntos sueltos donde estaba la boca y añade la mitad de puntos para conservar la curva (en la prueba, de 24 a 13). Al cortar una curva, cada mitad sigue a la original a menos de medio milímetro (antes 0,1 mm, que obligaba a meter muchos puntos). Vale también para «Cortar línea».
- **Hilo horizontal por defecto**: al crear una pieza, la línea de hilo sale horizontal (0°). «Realinear hilo» también deja el hilo horizontal salvo que marques «Hilo vertical». Si una pinza va «paralela al hilo» y el hilo corre a lo largo de ese borde, el aviso dice qué hacer: poner el hilo vertical o marcar «Eje perpendicular al borde».
- **Arco por inicio, centro y fin**: el segundo clic es el centro. Primero haces clic donde empieza el arco (si es un punto que ya existe, el arco sale de él), después en el centro (da el radio) y lo giras con el ratón hacia donde quieras; Mayús, de 15 en 15°. Se puede escribir el radio y el giro (+ antihorario, − horario). Sustituye al modo «por centro y radio».

## [0.26.0]

Las notas del 17 de diciembre: colores, cinta, ventanas, arco e iconos.

- **Modo oscuro gris carbón**, sin el azul marino: fondos, paneles, ventanas y lienzo en grises neutros.
- **Color de acento** (Ajustes → Apariencia): azul, verde azulado, verde, morado, naranja, grafito o «Como Windows» (el de Windows). Cambia la herramienta elegida, la pestaña, Patrón | Marcada, el botón Aplicar, las casillas y los botones principales. Se ve al momento; «Cancelar» lo deja como estaba. Con cualquier color, el texto encima se lee (si hace falta, sale en negro).
- **Cinta**: «Avanzado» se divide en dos pestañas. **Pieza** (Costuras, Hilo, Marcas, Pieza y Colocar) y **Confección** (Pinzas; Pliegues y holgura).
- **Personalizar barra rápida**, nueva: a la izquierda, las herramientas que aún no están, con buscador (sin tildes, también por palabras como «sisa» o «costura»); «+» o doble clic las añade. A la derecha, tu barra por secciones (BÁSICO, GEOMETRÍA, PATRONAJE), con flechas para ordenar y ✕ para quitar en cada fila.
- **Atajos de teclado**, nueva: buscador por lo que quieres hacer o por la tecla, una tarjeta por pestaña y cada tecla en su cajita («Ctrl» «Mayús» «S»).
- **Tabla de tallas**, nueva: una fila por talla con su botón de base, flechas para ordenar y ✕ para quitar. «Añadir talla» propone la siguiente (46 después de 44, XL después de L). Tablas para empezar: 36 a 44, 34 a 48, S a XL, XS a XXL e infantil 2 a 16. Debajo, cuántas tallas y saltos quedan.
- **Ficha técnica de la pieza**: el valor de cada dato en negrita.
- **Nombre de la pieza**: ya no se monta sobre la flecha del hilo ni sobre «HILO»; se aparta al otro lado.
- **Arco**, más fácil: el modo se elige con botones de opción (por tres puntos, por centro y radio, circunferencia) y la ayuda dice el paso («paso 2 de 3»). Por centro, el arco gira hacia donde mueves el ratón (horario o antihorario) y Mayús lleva los ángulos de 15 en 15°.
- **Iconos**: Punto, Punto en línea, Mover punto, Modelo y Taladro, nuevos (Punto ya no es una X parecida a Cruce; Modelo ya no es la misma camiseta que Crear pieza; Taladro es la cruz «+» del lienzo). Importar y Exportar DXF, Imprimir y Plotter tienen icono.
- **Enviar al menú**: el aviso dice que la pieza no se ha borrado, de dónde sale y cómo volver a ponerla.

## [0.25.0]

Rediseño según las imágenes, y modo oscuro.

- **Modo oscuro**: Ajustes → Apariencia: «Como Windows» (de serie), «Claro» u «Oscuro». Se ve al momento; «Cancelar» lo deja como estaba. En oscuro, todo cambia: cinta, barra izquierda, panel derecho, ventanas, avisos, lienzo (fondo azul marino, contorno cian, costura cian discontinua, lo que está bajo el ratón en naranja) y la marcada.
- **Barra izquierda clara**, con secciones plegables **BÁSICO**, **GEOMETRÍA** y **PATRONAJE** (se recuerda cuáles están plegadas) y, abajo, **Salir** y **Personalizar…**. Encogerla está en su clic derecho.
- **Herramienta activa en azul**, en la barra izquierda y en la cinta. Pestaña elegida en azul y subrayada; «Archivo» es una pestaña más. Patrón | Marcada con el elegido en azul.
- **Ayuda flotante**: la guía del paso es una tarjeta sobre el lienzo («Punto · Clic donde…», atajos y ✕).
- **Lienzo**: fondo blanco, cuadrícula más suave, contorno de las piezas en azul y más grueso, puntos como bolitas azules, línea de corte discontinua verde azulado, sin relleno de pieza. El hilo lleva el rótulo «HILO». La pieza elegida muestra «Margen: 1,00 cm» con su flecha.
- **Sin nombres de punto de serie** (como en la imagen): se encienden en Ver o en Ajustes.
- **Panel derecho**: «Coordenadas del Punto» y «Ficha Técnica de Pieza», cada dato con su icono, y el botón Aplicar en azul.
- Barra de estado: «X: … Y: … cm» y «Zoom: … %».

## [0.24.0]

Más pinzas.

- **Pinza**: das su sitio en el borde, el ancho (la mitad a cada lado) y el largo. Va siguiendo el hilo; también a escuadra con el borde o hacia el clic. Sin largo escrito, lo da el ratón. Se ve la pinza antes del segundo clic.
- **Taladro en la punta** de la pinza (antes, 1 cm antes).
- **Salida de pinza**: clic en una pata. Iguala las patas a la más corta y dibuja el pico que hay que dejar en el borde, hacia el lado de planchado. Si la pinza cambia, la salida se borra y se vuelve a hacer.
- **Anular pinza**: clic en la pinza y en la esquina del costado. Su ancho se quita en esa esquina, su largo baja por el costado y el costado se traza recto entre los dos puntos.
- **Pinza de doble punta**: rombo dentro de la pieza, con una punta a cada lado y un taladro en cada una.
- **Pinzas de refrenado**: varias pinzas pequeñas iguales repartidas por un borde (escote).
- «Crear pinza» ya no se llama «salida de pinza».

## [0.23.0]

Pestaña **Verificar**, grupos «Contorno» y «Revisar»; y copiar y pegar piezas.

- **Casar puntos**: dos clics en una pieza (principio y final de la costura) y dos en la otra. Dice el largo de cada costura, si casan o la diferencia, y a qué distancia del principio caen los piquetes de cada una.
- **Caminar pieza**: clic en la salida de la pieza quieta y en la de la que camina; al mover el ratón por el contorno de la quieta (o escribiendo el recorrido), la otra rueda por él, puesta por fuera como al coserlas, y se ve si el siguiente piquete de cada una casa o por cuánto no. Opción para recorrer la otra en el mismo sentido.
- **Perímetro**: lo que mide el contorno de una pieza, de costura y de corte.
- **Perímetro 2 puntos**: lo que hay por el contorno entre dos sitios, por el lado corto y por el largo.
- **Entre piquetes**: la distancia por el contorno de cada piquete al siguiente, con los piquetes numerados en la pieza.
- **Terminado**: revisa todas las piezas y dice qué le pasa a cada una: repetida, otra con el mismo nombre, sin nombre propio, sin margen, sin hilo o con el hilo fuera, contorno que se cruza o que no cierra con sus márgenes, piquete fuera del contorno o pinza mal hecha.
- **Limpiar**: quita los puntos sueltos (sin línea, cota ni regla) y las líneas sin largo. Ctrl+Z lo deshace.
- **Copiar y pegar piezas** (Editar, Ctrl+C / Ctrl+V): con sus líneas, puntos, escalado, piquetes, taladros, textos, pinzas, pliegues y fruncidos. Se pega al lado de lo que ya hay, también en otro proyecto. Los datos del modelo (tejido, cortar…) y las reglas numeradas no viajan con la pieza.

## [0.22.0]

- **Exportar DXF** (Archivo): AAMA o ASTM D6673, solo la talla base o todas las tallas (nido escalado: un bloque por talla). Cada pieza lleva el corte, la costura, los puntos de esquina y de curva, los piquetes, el hilo, las líneas internas (y el lomo), los taladros, los textos y sus datos (nombre, talla, cantidad —en ASTM como derechas,izquierdas— y tejido). Unidades en mm («Units: METRIC»). **Sin comprobar en AccuMark**: está hecho con la descripción pública del formato.
- **Importar DXF** (Archivo): abre un DXF AAMA o ASTM (también en pulgadas, con polilíneas ligeras y bloques colocados). De cada pieza toma la talla base: contorno (de la costura si la trae, con su margen), esquinas y curvas, piquetes, hilo, taladros, líneas internas y nombre, y la tabla de tallas del archivo. Las demás tallas no se convierten en escalado.
- **Imprimir a escala real** (Archivo, Ctrl+P): el patrón (talla base) o, en Marcada, la marcada, a tamaño real 1:1. Si no cabe, se parte en hojas con 1 cm de solape; cada hoja lleva su fila y columna, la línea de pegado y un cuadro de 10 × 10 cm para comprobar con una regla que la impresora no ha escalado. Sirve también para un plotter o para «Microsoft Print to PDF».
- **Exportar para plotter (PLT)** (Archivo): HP-GL a escala real (40 unidades por mm) con el patrón o la marcada.

## [0.21.0]

- **Hilo a lo largo de la tela**: cada pieza entra en la marcada girada para que su hilo vaya paralelo al orillo. Antes entraba tal como está dibujada (con el hilo vertical quedaba atravesada). **Las marcadas guardadas con versiones anteriores cambian de forma**: revísalas (lo que choque sale en rojo).
- **Voltear** refleja la pieza de arriba abajo, así el hilo sigue en el mismo sentido (lo que pide la otra pieza de un par). En las piezas con «Par» en el Modelo, la segunda copia sale ya volteada de la bandeja.
- **Ajustes de la marcada** (panel derecho): código (con «Sugerir»: referencia, tejido, ancho, tallas y fecha), separación entre piezas, resguardo al orillo (línea discontinua en la tela), tejido tubular (bloque sin fin: los bordes son dobleces, sin resguardo), si se puede girar 180° y si se puede voltear.
- **Límites de tendido por categoría**: categoría con capas máximas y largo máximo de tendido. «Guardar categoría» la recuerda en este equipo para elegirla después.
- **Hilo respetado**: con una tela de un sentido no deja girar 180° (avisa de dónde cambiarlo); si la tela no se voltea, tampoco deja voltear.
- **Avisos con su motivo**: cada pieza en rojo dice qué le pasa (se sale de la tela, entra en el resguardo del orillo, se solapa, está más cerca que la separación, girada contra el sentido de la tela o volteada sin poder). «Arrimar» deja la separación.
- **Datos de la marcada**: largo usado, aprovechamiento, prendas, consumo por prenda y, con orden de producción, capas necesarias y tela total; avisa si pasa de las capas o del largo máximos, si no llega al aprovechamiento mínimo o si falta alguna talla de la orden.
- **Bandeja más limpia**: una entrada por pieza y talla con cuántas faltan («Delantero · 40 ×3»); las ya colocadas no salen.
- **Pasar a la marcada** (orden) lleva también la separación, los límites del tendido y si se puede girar 180° (tela de dos sentidos).
- **Archivos**: formato 13 (guarda los ajustes de la marcada). Los archivos de la 0.21 no se abren en versiones anteriores.

## [0.20.0]

- **Crear pinza (salida de pinza)** (Avanzado › Confección): pon dos piquetes en el borde y un taladro en el ápice, y haz clic en el taladro. Sale la pinza con la boca en los piquetes y el ápice en el taladro (las marcas de partida se cambian por las de la pinza). Con «Igualar al lado más largo» o «al más corto», las dos patas quedan iguales: la boca de la otra pata se alarga o acorta a lo largo de ella y el borde la sigue. Clic en una pata de una pinza que ya existe: la iguala.
- **Arco** (Crear › Línea): por tres puntos (inicio, punto de paso y fin) o por centro y radio con ángulo inicial y final (antihorario desde la horizontal). Con «Circunferencia completa», centro y radio. Ratón o valor, con vista previa.
- **Girar pieza por grados** (#1/#2): con «El ángulo es dónde queda el hilo», escribe a cuántos grados de la horizontal quieres el hilo y la pieza gira lo justo. Al girar se ven el centro de giro, el ángulo y el sentido (horario o antihorario), y al terminar lo dice (#56).
- **Casar bordes** (#52, Avanzado › Colocar): clic en el borde de la pieza que mueves y en el borde de la otra; se coloca encima por fuera, sin deformarse, aunque esté inclinado. Con «Unir las piezas después», las une. Si los bordes no miden lo mismo, avisa de la diferencia.
- **Enviar al menú** (Avanzado › Colocar): guarda la pieza elegida (o las que rodees con el rectángulo de selección) aparte, fuera de la mesa, de la marcada y de la orden. En el panel derecho, «Piezas aparte» las lista con «Sacar».
- **F2 y F10**: F2 salta del dibujo al primer valor de la herramienta y vuelve; F10 cambia entre Patrón y Marcada (como Ctrl+1 / Ctrl+2).
- **Guía del comando con ✕**: la tira de arriba del dibujo (herramienta y paso) se cierra con su ✕ y vuelve a salir al elegir otra herramienta.
- **Taladro**: se dibuja como una cruz «+», sin nombre.
- **Archivos**: formato 12 (guarda las piezas aparte). Los archivos de la 0.20 no se abren en versiones anteriores.

## [0.19.0]

- **Nueva pestaña Producción.**
- **Modelo** (Producción › Modelo…): la ficha de la prenda. Referencia y descripción, tejidos con su ancho (lista con 90, 140, 145, 150 y 160 cm, o escrito a mano) y, para cada pieza, de qué tejido es, cuántas se cortan, si van por pares (izquierda y derecha) y en qué tallas («38-42, 46»; vacío = todas). Debajo del nombre de la pieza sale solo «Cortar 2 (par) · Principal». En los textos de pieza, `{corte}` pone lo mismo.
- **Costura distinta por talla**: en «Margen», el campo «Solo tallas» (p. ej. 44-48) pone ese margen solo en esas tallas; la talla base sigue con el margen general. Se ven y se quitan en el Modelo.
- **Orden de producción** (Producción › Orden de producción…): número, tejido con ancho y largo disponible, límites del tendido (largo máximo, capas máximas, aprovechamiento mínimo, separación entre piezas), dirección del tejido (un sentido o dos), casado de cuadro o raya y cantidad por talla con su total.
- **Línea de casado** (Producción): clic en una línea de una pieza para marcar dónde tiene que casar el cuadro o la raya (otro clic la quita). Se dibuja en violeta.
- **Hoja de orden**: se guarda como página y se abre en el navegador para imprimirla o guardarla en PDF. Lleva los datos de la orden, las cantidades por talla, las piezas a cortar de ese tejido con su total, las de otros tejidos y las líneas de casado.
- **Pasar a la marcada**: la marcada toma el ancho de la orden, la cantidad por talla y, de cada pieza, cuántas se cortan (0 si es de otro tejido; solo en sus tallas).
- **Archivos**: formato 11 (guarda el modelo y la orden). Los archivos de la 0.19 no se abren en versiones anteriores.

## [0.18.1]

- **Línea sin encadenar sola**: al hacer clic en el final de una línea (o de un rectángulo, una cota, un hilo…), si la mano se movía un poco al soltar, la app cerraba la línea y empezaba otra. Ahora el segundo clic siempre termina y la herramienta espera un inicio nuevo. Arrastrar en el primer paso sigue haciendo la línea de una vez.
- **Recuadro de valores que no tapa**: sale separado del cursor y del lado contrario a la línea que dibujas (más allá de su final); sin nada empezado, arriba a la derecha. Se puede escribir directamente, sin hacer clic dentro.
- **Borrar cotas una a una**: con Medir, el panel derecho lista las cotas con un botón «Borrar» en cada una. Un clic en una cota (en el lienzo o en la lista) la elige y Supr la borra. Ctrl+Z la recupera.
- **Ventana de reglas más clara**: explica qué es una regla, la lista dice «Aún no hay reglas» en vez de un cuadro gris vacío, cada regla se ve con su número, nombre, salto y puntos que la llevan, y «Guardar regla» destaca sobre los demás botones.

## [0.18.0]

- **Nueva — Biblioteca de reglas** (Escalado › Reglas…): guarda reglas de escalado con número (1 a 9999) y nombre, una vez. En el panel del punto (o de varios puntos elegidos), «Regla nº» + «Poner regla» se la pone. Si cambias una regla, cambian todos los puntos que la llevan; si borras una regla, los puntos se quedan con su escalado. «Exportar CSV…» saca las reglas en una hoja (cm, separado por «;»). Al cambiar las tallas, las reglas se ajustan como los puntos.
- **Regla enlazada y tallas alteradas**: un punto con regla queda enlazado a su número. Si retocas a mano una talla, el panel dice «Tallas alteradas: 44» (y la marca con *); al cambiar la regla, el punto sigue la regla nueva y conserva su retoque. «Volver a la regla» quita los retoques. Quitar el escalado o borrar la regla suelta el enlace.
- **Ver el escalado de dos formas**: en el panel del punto, «Ver el total de cada talla desde la base» enseña cuánto se ha movido en total en cada talla (la base, 0) en vez de salto a salto. Se escribe igual en las dos formas; la app guarda los saltos.
- **Repartir por igual**: con el total de la talla más pequeña y el de la más grande, reparte lo mismo en cada salto a cada lado de la base.
- **Medidas en todas las tallas**: si la pieza escala, su panel enseña por cada talla el perímetro de costura, el de corte y el área.
- **Pliegues más limpios**: el pliegue plano deja 2 líneas (doblez y colocación) y el hueco o encontrado 3 (dos dobleces y el centro), en vez de 3 y 5. El tejado del margen sale igual. Los puntos que salen solos en las líneas de pliegue y de hilván ya no llevan rótulo (P13, P42…); se ve si los eliges o pasas por encima. Los pliegues de archivos antiguos se quedan como estaban.
- **Pliegue con vista previa**: el primer clic deja una marca grande y dice qué falta; sin profundidad avisa «Escribe la profundidad para ver el pliegue»; con ella se ven en vivo la tela que se añade y las líneas que quedarán.
- **Ajustar pinza con «Aplicar»**: con boca, largo o «Cambiar el lado de planchado», el clic elige la pinza y enseña cómo quedará (la pata hacia la que se planchará, resaltada); se aplica con «Aplicar», Intro u otro clic en la misma pinza. Sin nada escrito, el clic sigue diciendo sus medidas.
- **Línea con desplazamiento — recuadro de valores**: junto al cursor se ven el inicio y el fin en X/Y, ΔX y ΔY (y si van invertidos), la distancia y el ángulo.
- **Cotas elegidas**: con Seleccionar, clic en una cota la elige (Ctrl+clic suma o quita; el rectángulo también las coge) y Supr la borra.
- **Nueva — Curva 2 puntos** (Crear › Línea): clic en el inicio, clic en el final (o largo y ángulo) y clic para abombarla, o escribe la flecha (lo que se abomba en el centro: + a la izquierda, − a la derecha). Con todo escrito, Intro o «Aplicar». Con flecha 0 sale una recta.
- **Nueva — Pieza a pieza** (Verificar › Medir): clic dentro de dos piezas y da la distancia más corta entre sus líneas de corte (0 si se tocan o se montan).
- **Nueva — Entre líneas** (Verificar › Medir): clic en dos líneas o curvas y da la distancia más corta (0 si se cruzan).
- **Marcada — pieza a borde**: al elegir una pieza colocada, el panel dice a cuánto está de cada orillo, del inicio y del final de la marcada, y de la pieza más cercana.
- **Botón «Aplicar» igual en todas las herramientas** que lo tienen (antes decía Mover, Girar, Copiar, Crear punto…).
- **Nueva — Cotas que se quedan** (Verificar › Medir): al medir entre dos sitios, la medida se queda dibujada en el lienzo (casilla «Dejar la cota dibujada», marcada de serie). Si los extremos están en puntos, la cota va enlazada a ellos: al mover un punto, la medida se actualiza. Si se borra uno de sus puntos, la cota sale en rojo como «cota rota» (Ctrl+Z la arregla). Si los puntos escalan, pone de qué talla es la medida, y con «Ver todas las tallas» enseña la de cada talla. No se imprime ni sale en la marcada.
- **Borrar cotas**: «Borrar cotas» quita todas; con Medir, Mayús+clic sobre una cota quita solo esa.
- Formato **.gbc v10** (guarda las cotas). Los archivos antiguos se abren; los nuevos no se abren en versiones anteriores.
- **Escalado que se mantiene**: al cortar una línea con un extremo escalado y el otro sin regla, el punto del corte ya no pierde el escalado: lleva la parte que le toca (a mitad de la línea, la mitad). Lo mismo al abrir piezas y al añadir puntos.
- **Intersección con regla**: el punto de cruce de dos líneas escaladas lleva su propia regla, calculada para que siga en el cruce en todas las tallas. Si ninguna de las dos escala, el punto no escala.
- **Nueva — Línea con desplazamiento** (Crear › Línea): clic sobre una línea (o en uno de sus puntos) y escribe ΔX y ΔY; Intro o «Aplicar» crea la línea del clic al punto desplazado. «Invertir X» e «Invertir Y» cambian el signo (hacia la izquierda, hacia abajo, o los dos). Un campo vacío lo decide el ratón. Si el clic cae en mitad de la línea, esta se parte ahí. Junto al cursor se ven ΔX, ΔY, la distancia y el ángulo.

## [0.16.3]

- **Barra rápida sin nombres cortados**: los nombres largos pasan a dos renglones («Copiar / regla», «Guardar / como») en vez de cortarse con «…». Perpendicular se llama «Escuadra» en la barra.
- **Corregido — Fruncido en abanico que daba la vuelta**: si el tramo abierto pasaba a medir más que el resto de la pieza, el fruncido y sus líneas de hilván se iban por el otro lado del contorno (por las esquinas). Ahora se quedan en el borde que se frunce.
- **Nota del fruncido**: «Fruncir de A a B cm» va a lo largo del borde fruncido (en un costado, en vertical) y ya no quita el nombre de la pieza. La nota mide 5 mm de verdad, como las anotaciones: por eso crece y mengua con el zoom.
- **Crear trazo guía mientras eliges**: los extremos que faltan por unir salen en rojo y el texto de ayuda dice cuántos quedan, o que el contorno ya está cerrado.
- **Esquina / curva y Quitar punto**: marcan desde el principio los puntos donde se puede hacer clic (los de en medio de las líneas); si no hay ninguno, lo dicen al elegir la herramienta.
- Comprobado con una prueba: al mover una pieza espejo, sus líneas internas, textos, taladros y el hilo se mueven con ella (quedó arreglado en 0.16.2).

## [0.16.2]

- **Corregido — Pinzas seguidas sin tejado**: si dos pinzas compartían el tramo de borde entre ellas, la segunda no hacía tejado y el margen se metía por sus patas (se veía sobre todo en pinzas inclinadas). Ahora las dos hacen su tejado.
- **Corregido — Dibujo suelto al mover la pieza espejo**: al mover una pieza espejo se quedaba atrás una copia de sus líneas (la «cuadrícula fantasma»). Ahora solo se copia lo que comparte con la otra pieza y lo demás se mueve con ella. Las piezas que salen de un trazo siguen dejando el trazo donde estaba.
- **Unir piezas más fácil**: se pueden unir dos piezas cuyos lados coinciden en el sitio aunque no sean la misma línea (por ejemplo, después de cortar y mover). Si no coinciden, explica cómo colocarlas con «Colocar y girar».
- **Crear trazo avisa antes**: al primer clic derecho comprueba que el contorno cierra; si no, dice por qué, en vez de pasar en silencio a las líneas internas.
- **Ajustar pinza**: «Ver la pinza cerrada» se queda cerca de la pinza (antes giraba el borde entero y la línea salía de la vista). El lado de planchado se ve claro: la pata hacia la que se plancha sale en naranja, con una flecha más grande.
- **Textos que no se cortan**: los rótulos de los campos del panel derecho y del recuadro de valores pasan a varias líneas si no caben.
- **Cinta con la ventana estrecha**: si no caben todas las herramientas, salen flechas ‹ › en los lados para llegar a las ocultas (la rueda del ratón también sirve).

## [0.16.2]

- **Corregido — Textos cortados**: las etiquetas de los campos del panel derecho y de los cuadros de valores («Profundidad al otro extremo (cm, vacío = igual)», «Ángulo desde la horizontal…») ahora se parten en varias líneas en vez de cortarse.
- **Cinta con ventana estrecha**: cuando las herramientas no caben, aparece una barra para desplazarla (antes solo se movía con la rueda del ratón, sin ninguna pista).
- **Pinza**: una flecha naranja marca hacia qué lado se plancha. Se nota al cambiar el lado con «Ajustar pinza».
- **Colocar y girar**: el texto de ayuda dice «paso 1 de 4»… «paso 4 de 4» (son cuatro clics: punto y línea de la pieza, punto y línea de destino).
- **Avisos**: el aviso rojo desaparece al cambiar de herramienta.

## [0.16.1]

- **Corregido — Hilo fuera de la pieza**: al mover, girar o alargar líneas del contorno (o aplicar holgura), si la línea de hilo se quedaba fuera de la pieza, ahora vuelve dentro con el mismo ángulo (más corta si no cabe). Se deshace con el cambio. Un hilo que pongas fuera a propósito no se toca.
- **Holgura sin línea de referencia**: ya no hace falta dibujar una línea interna. Haz clic directamente en el costado; vale para «Igual en todo el costado» y «Solo en un tramo». Para el degradado sigue haciendo falta la línea de referencia (pecho, cadera…), y si falta lo dice.
- **Holgura más clara**: el campo se llama «Holgura total de contorno» y el aviso dice lo que se va a aplicar, por ejemplo «se aplicarán +2,00 cm en este costado (50 % por medio patrón)». Nueva casilla «Pieza entera: toda la holgura en el único costado elegido» (con 4 aplica los 4 cm en ese costado). Con 0 avisa «Escribe una holgura distinta de 0».
- **Corregido — Pliegue «Solo marcar»**: la vista previa ya no anuncia «+X cm de tela» (dice «Solo marcas: no añade tela»). El área de la pieza no cambiaba; solo el aviso era engañoso.

## [0.16.0]

**Confección** (Avanzado › Confección): pinzas, pliegues, fruncidos y holgura repartida.

- **Pinza**: escribe la boca, clic en el borde (centro de la boca) y clic en el ápice. Largo y retroceso del ápice opcionales. Pone piquetes en la boca y un taladro junto al ápice (se puede desmarcar).
- **Trasladar pinza**: clic en una pata y clic en otro sitio del borde; gira esa parte del patrón alrededor del ápice. Toda la pinza o solo una parte («50» o «50 %»): con una parte quedan dos pinzas.
- **Ajustar pinza**: con boca o largo escritos, clic en la pinza los cambia; con los campos vacíos te dice sus medidas. También cambia el lado de planchado y enseña la pinza cerrada al pasar por encima.
- **Pliegue**: plano, hueco o encontrado, con otra profundidad en el otro extremo si es cónico. De borde a borde, hasta un punto dentro de la pieza (abre en abanico), cosido hasta una altura (taladro donde termina la costura) o flotante. «Solo marcar» no añade tela. Deja sus líneas y piquetes.
- **Fruncido**: escribe el largo a fruncir y la medida final (o Mayús+clic en la línea donde se cose: la medida se copia), clic donde empieza y donde acaba el tramo. Abre la pieza lo que falta (en paralelo o en abanico), pone piquetes de reparto y la nota «Fruncir de A a B cm», y si quieres dos líneas de hilván. Si la línea donde se cose cambia después, el panel avisa.
- **Holgura**: escribe la holgura total; por cada pieza, clic en su línea de referencia (pecho, cadera…) y en su costado, y «Aplicar». Se reparte a partes iguales (o con el % de la primera pieza) y cada costado sale total × % ÷ 2, con degradado hasta sus extremos, igual en todo el costado o solo en un tramo. Negativa, quita holgura.
- **Margen con tejado**: en pinzas y pliegues planos, el margen se corta con la pinza o el pliegue doblado hacia su lado de planchado, y al desplegar sale el pico.
- Pinzas, pliegues y fruncidos viajan con la pieza al moverla, girarla, invertirla, desdoblarla, hacer espejo, cortarla o unirla.
- El panel de la pieza cuenta pinzas, pliegues y fruncidos, y explica por qué una pinza no es válida (se dibuja en rojo).
- Formato **.gbc v9** (los archivos antiguos se abren; los nuevos no se abren en versiones anteriores).

Limitaciones de esta versión: los pliegues hueco y encontrado aún no hacen tejado (llevan el margen normal); al trasladar una pinza, las líneas internas, taladros y textos de la parte que gira no se mueven; partir o unir una pata quita la marca de pinza (Ctrl+Z la devuelve).

## [0.15.1]

- **Escalado de varios puntos a la vez**: elige varios puntos con el rectángulo de selección (o suma y quita puntos sueltos con **Ctrl+clic**) y en el panel derecho sale «Escalado de N puntos». Escribe los saltos una vez y «Aplicar regla» la pone en todos; «Quitar regla a todos» la quita. Se deshace de una vez. Si los puntos ya tenían reglas distintas, las casillas salen vacías y lo que escribas las sustituye.
- **Texto del escalado más claro**: cada casilla es lo que se mueve el punto en ese salto de talla (36→38, 38→40…), no un total desde la talla base.
- **Corregido — Línea sobre otra línea**: si el inicio o el final de una línea cae en mitad de otra, esa línea se parte ahí y las dos comparten el punto (antes el punto quedaba suelto, fuera de la otra línea). Funciona también sobre el contorno de una pieza, y se deshace de una vez.
- **Corregido — Pieza repetida**: con la herramienta Pieza ya no se puede crear dos veces la misma pieza haciendo clic en el mismo contorno; avisa «Ya hay una pieza con ese contorno».
- **Corregido — Piquete repetido en una esquina**: ya no se pueden poner dos piquetes en la misma esquina (uno desde cada línea que llega a ella).

## [0.15.0]

**Acabado de pieza** (Avanzado › Costuras, Hilo y Marcas).

- **Taladro**: clic dentro de la pieza para poner la marca (círculo con cruz, 0,3 cm de serie). Clic en un taladro y clic en otro sitio lo mueve; Mayús+clic lo quita.
- **Anotación**: textos dentro de la pieza, del alto que quieras y con ángulo. `{pieza}` pone el nombre de la pieza y `{talla}` la talla base, y se actualizan solos. Se mueven y se quitan igual que los taladros.
- **Piquete en la mitad del ángulo**: en Piquete, marca «En una esquina: en la mitad del ángulo» y haz clic en una esquina; el piquete sale de la esquina del corte hacia dentro.
- **Hilo al bies**: clic en una pieza y su hilo queda a 45°. «Realinear hilo» gira la pieza para cortarla al bies.
- **Margen en un tramo**: clic en dos sitios de una línea del contorno y ese tramo lleva el margen que escribas (por ejemplo, más margen en la cremallera). La línea se parte sola en esos dos sitios.
- Mover, girar, invertir, espejo, desdoblar, cortar y unir piezas llevan consigo los taladros y los textos.
- Los archivos guardados con esta versión no se abren en versiones anteriores; los antiguos se abren sin problema.

## [0.14.1]

- **Barra de la izquierda a tu gusto**: botón «Personalizar…» debajo de los iconos (o clic derecho en uno). Marca las herramientas que quieres, búscalas por nombre, ordénalas con Subir/Bajar o vuelve a la barra de serie.
- **Más valores en el pop-up** (clic derecho o izquierdo con valores exactos):
  - **Línea**: longitud y **ángulo desde la horizontal** (por ejemplo 90° = vertical hacia arriba).
  - **Paralela**: **número de copias**; salen a 1, 2, 3… veces la distancia y se deshacen de una vez.
  - **Punto en línea**: **número de puntos**; sin distancia reparten la línea en partes iguales, con distancia van cada tantos cm (o %).
- **Girar** (pieza y línea): ves a cuántos grados queda **respecto a la horizontal** mientras giras; al pasar por encima de una pieza ves el ángulo de su hilo, y también en el panel de la pieza.
- **Corregido**: al desdoblar una pieza dos veces quedaba un tramo del contorno sobre el eje del segundo doblez (la línea salía mitad continua, mitad discontinua). Ahora ese tramo pasa a ser parte del doblez.

## [0.14.0]

**Colocar piezas** (Avanzado › Colocar).

- **Mover pieza**: clic dentro y clic donde va, o arrástrala; o Δx y Δy exactos.
- **Girar pieza**: gírala con el ratón alrededor de su centro (Mayús: de 15 en 15°) o escribe el ángulo.
- **Invertir pieza** (Mayús+F9): izquierda ↔ derecha, arriba ↔ abajo o las dos.
- **Colocar y girar** (Mayús+F12): punto y línea de una pieza sobre punto y línea de otra (por ejemplo, hombro con hombro).
- **Realinear hilo**: la pieza gira lo mínimo para dejar el hilo vertical (u horizontal).
- **La pieza se separa sola**: si comparte líneas con el trazo del que salió o con otra pieza, al colocarla pasa a tener su propio dibujo y el trazo se queda donde estaba.
- Todas con vista previa mientras mueves el ratón y con deshacer.

## [0.13.2]

- **Borrar** de la cinta (Editar › Borrar) ya borra lo elegido, también lo elegido con un rectángulo; si no hay nada elegido, te dice cómo elegirlo.
- **Arrastrar con vista previa**: en cuanto empiezas a arrastrar (una línea nueva, un punto, una copia…) ves cómo va a quedar mientras mueves el ratón.
- Al mover una línea con Seleccionar se ven también las líneas que la siguen.
- Las vistas previas se ven más (trazo más grueso).
- El **aviso** sale flotando encima del lienzo y se quita solo: la guía de arriba ya no crece ni encoge.

## [0.13.1]

**Revisión de todas las herramientas** para que hagan lo que esperas, también si nunca has usado un CAD.

- **Ratón o valor**, como en AccuMark: los campos de distancia, tamaño o ángulo vienen vacíos y entonces decides con el ratón (con la medida al lado del cursor); si escribes un valor, se usa ese.
- **Arrastrar funciona**: pulsar en un sitio y soltar en otro cuenta como dos clics. Puedes dibujar una línea, un rectángulo o el hilo arrastrando, y mover o copiar una línea arrastrándola.
- **Línea**: cada línea son dos clics (ya no encadena).
- **Rectángulo**: clic en una esquina y en la opuesta (o escribe ancho y alto).
- **Paralela**: después de crearla vuelve a pedir la línea; ya no se apilan copias. La distancia la marca el ratón si no la escribes.
- **Nada duplicado**: ninguna herramienta crea una línea encima de otra igual.
- **Punto en línea** y **Cortar línea**: sin valor, en el sitio donde haces clic.
- **Mover punto**: el punto sigue al ratón y lo dejas con un clic.
- **Copiar / Mover línea**: se agarra por donde haces clic y se suelta donde quieras.
- **Cambiar largo**, **Perpendicular** y **Mover paralelo**: con el ratón si no escribes la medida.
- **Seleccionar**: arrastra en vacío para elegir un área (Mayús suma) y **Supr** borra todo lo elegido de una vez; arrastra una línea para moverla.
- **Mover puntos**: arrastra uno de los elegidos y se mueven todos.
- **Quitar punto / Esquina-curva**: al pasar por una línea se marcan los puntos que se pueden usar.
- **Hilo**: dos clics dentro de la pieza. **Medir**: clic en una línea y te dice su largo.
- **Avisos visibles**: si algo no se puede hacer, lo dice en rojo en la guía de arriba y explica qué hacer.

## [0.13.0]

**Construir piezas**, como en AccuMark pero más sencillo.

- **Crear trazo** (Crear › Pieza): elige las líneas del contorno en cualquier orden y clic derecho; después, si quieres, las líneas internas (cadera, centro…) y clic derecho otra vez.
- **En lomo**: marca la casilla y elige primero la recta del lomo; la pieza sale **entera**, reflejada, y el lomo queda dibujado con punto y raya.
- **Desdoblar** (Avanzado › Pieza): clic en un tramo recto del contorno y la pieza se completa; costuras y piquetes se copian.
- **Pieza espejo**: copia reflejada de una pieza sobre una recta (izquierda / derecha).
- **Cortar pieza**: clic en la pieza y en una línea que la atraviese; salen dos piezas («Nombre-1» y «Nombre-2») con su costura en el corte.
- **Unir piezas**: clic en dos piezas que comparten un lado; la unión queda como línea interna.
- Las piezas guardan sus **líneas internas** (.gbc pasa a la versión 7; los proyectos de antes se abren igual).

## [0.12.1]

**Avisos con el diseño de GEBECAD** en lugar de los cuadros de Windows.

- **Actualización**: «GEBECAD X disponible», las novedades completas y con formato (negritas y viñetas) en una zona con desplazamiento, y botones **Instalar ahora** / **Más tarde**.
- **Guardar cambios**: botones **Guardar**, **No guardar** y **Cancelar**.
- **Recuperar trabajo**: **Recuperar** / **Descartar** (cerrar la ventana nunca borra el trabajo).
- **Acerca de** con el logo y la versión; los errores y avisos usan el mismo diseño.
- Intro elige el botón principal (en verde azulado) y Esc cancela.

## [0.12.0]

**Modificar líneas y puntos**: la pestaña Modificar trae las herramientas para corregir un trazo ya dibujado.

- **Líneas con esquinas y curvas**: cada punto intermedio de una línea es esquina o curva. Los proyectos de antes se abren igual (.gbc pasa a la versión 6).
- **Mover paralelo**: desplaza una línea una distancia exacta; si a un extremo llega una sola recta, esta se alarga o acorta en su dirección (subir un bajo deja los costados rectos).
- **Mover línea**, **Girar línea** (sobre un extremo, en grados) y **Hacer paralela** (gira una recta hasta dejarla paralela a otra).
- **Cambiar largo**: alarga o acorta por el extremo que elijas, sumando una cantidad o dejando un largo total.
- **Cortar línea**: a una distancia desde Ini o Fin, a un porcentaje, con el botón **Mitad** del pop-up o por un punto que ya está en la línea.
- **Unir líneas**: elige las líneas seguidas y clic derecho; la forma no cambia.
- **Añadir punto**, **Quitar punto**, **Esquina / curva** y **Reducir puntos** (quita los puntos que sobran sin mover la línea más de 0,5 mm).
- **Mover puntos** (varios a la vez, con rectángulo) y **Alinear puntos** (sobre la recta de dos puntos; Mayús para horizontal o vertical).
- **Copiar línea** y **Línea espejo** en la pestaña Crear.
- Cortar, unir o recortar una línea de una pieza actualiza la pieza, sus costuras y sus piquetes; los puntos nuevos reciben una regla de escalado repartida.
- **Teclas de AccuMark**: Mayús+F6 Rectángulo, Alt+7 Línea, Alt+8 Curva, Ctrl+F4 Paralela, Ctrl+F9 Unir líneas (U también une).
- **Deshacer y Rehacer en gris** cuando no hay nada que deshacer o rehacer.
- El **buscador** ya no mezcla resultados que solo coinciden por la descripción cuando hay coincidencias por el nombre.

## [0.11.0]

**Menú nuevo por tareas y valores exactos junto al cursor**, pensado para quien viene de AccuMark y para quien empieza.

- **Cinta por tareas**: Archivo, Crear, Editar, Modificar, Avanzado, Verificar, Escalado y Ver, con botones con icono y nombre agrupados (Punto, Línea, Pieza, Piquete…). Solo aparecen herramientas que funcionan. Recuerda la última pestaña.
- **Archivo** abre un panel con las acciones y los **archivos recientes** (hasta 8). Si uno ya no existe, avisa y lo quita.
- **Barra rápida** a la izquierda: trae las herramientas de siempre y se personaliza con el clic derecho (en la cinta: «Añadir a la barra rápida»; en la barra: quitar, subir, bajar). Se restablece desde Ajustes.
- **Guía del paso** encima del lienzo: qué herramienta usas, qué toca hacer ahora y qué hace cada botón del ratón.
- **Buscador de comandos (Ctrl+K)**: escribe «costura», «paralela»… e Intro.
- **Valores exactos (pop-up)**: pulsa **izquierdo + derecho a la vez** (como en AccuMark) o **Tab** sobre el lienzo. Es «el clic que harías ahí, pero con valores escritos». En Punto en línea: **Ini / Fin**, valor o **%** y una **flecha** que muestra desde dónde y hacia dónde se mide.
- **Calculadora en todos los campos**: puedes escribir `12,5+3`, `(40-2)/4` o `50%`.
- **Teclas de AccuMark**: **M** = Rectángulo. Mover punto pasa a la **X**.
- Las herramientas de un solo clic actúan **al soltar** el botón, para que el doble botón no deje hecho el primer clic. Seleccionar y arrastrar no cambian.
- **Atajos de teclado** en una ventana propia, generada con todas las herramientas.
- **Más fluido**: la geometría (curvas, costuras, tallas) ya no se recalcula en cada movimiento del ratón.
- **Nombres de los puntos** que nunca se pisan; **Ver todo** incluye la costura.

## [0.10.0]

**Marcada manual** (selector «Patrón | Marcada» arriba, o Ctrl+1 / Ctrl+2).

- **Orden de marcada**: ancho de la tela, cantidad por talla y piezas por prenda (por ejemplo, manga × 2).
- **Bandeja** con las piezas pendientes: clic en una y clic en la tela para dejarla.
- **Se arrima sola** a la izquierda hasta tocar otra pieza o el inicio de la tela (se puede desactivar).
- Clic en una pieza colocada para moverla; **R** gira 180°, **F** voltea, **B** arrima, **Supr** la devuelve a la bandeja.
- **Solapes y piezas fuera de la tela en rojo**.
- **Largo** de la marcada y **aprovechamiento** en vivo.
- Todo se deshace con Ctrl+Z y se guarda en el proyecto (.gbc versión 5).

## [0.9.0]

**Ajustes** (botón ⚙ arriba a la derecha, Archivo → Ajustes o Ctrl+,).

- **Unidades**: centímetros o milímetros para escribir y ver todas las medidas. Los valores escritos en las herramientas se convierten solos.
- **Dibujo**: mostrar u ocultar la rejilla y los nombres de los puntos; activar o desactivar el imán a los puntos.
- **Proyectos nuevos**: margen de costura y tabla de tallas por defecto.
- **Copia de recuperación automática** (cada 5 minutos por defecto): si GEBECAD se cierra de forma inesperada, al volver a abrirlo te ofrece recuperar el trabajo.
- **Buscar actualizaciones al abrir** (desactivado de serie: GEBECAD no se conecta a Internet si no lo pides).
- **Barra de herramientas compacta**, también desde Ajustes.
- Todos los ajustes se recuerdan en este ordenador.

## [0.8.0]

Pulido de la interfaz y de las herramientas.

- **Menú superior compacto** de verdad (el de Windows 11 era demasiado alto), con desplegables limpios.
- **Nombres de los puntos legibles**: con fondo suave, y si hay varios puntos en el mismo sitio se muestran juntos («P2 · P3») en vez de pisarse.
- **Barra lateral** más ordenada: nombres completos («Perpendicular»).
- **Línea**: ahora empieza y termina en cualquier sitio (con imán a los puntos) y sigue encadenando hasta Esc. Muestra longitud y ángulo; Mayús fija ángulos de 45°; campo opcional de longitud fija.
- **Punto**: si haces clic sobre una línea, el punto queda exactamente en ella; sobre un punto existente, lo selecciona en vez de duplicarlo.
- **Rectángulo**: si pones la esquina sobre un punto, usa ese punto (sin duplicados).
- **Crear pieza con un clic** dentro de un contorno cerrado (se ilumina al pasar el ratón). Sigue funcionando elegir las líneas una a una.

## [0.7.0]

Más fácil y mejor acabado.

- **Barra superior en una sola fila**, más baja: menú a la izquierda y comandos como iconos a la derecha.
- **Barra lateral plegable** (botón ☰): solo iconos o iconos con nombre. Se recuerda para la próxima vez.
- **Arrastra los puntos** con Seleccionar: ves en vivo cómo cambian líneas y piezas. Mayús: solo horizontal o vertical.
- **Resaltado** del punto o la línea que hay bajo el cursor.
- **Medidas en vivo** al dibujar líneas, curvas y rectángulos.
- **Cambia el nombre de los puntos** en su tarjeta.
- **Zoom con el teclado**: + y − para acercar y alejar, 0 para ver todo.
- Los nombres de los puntos se ocultan cuando alejas mucho la vista.

## [0.6.0]

Escalado, como en AccuMark pero más directo.

- **Tabla de tallas** del proyecto (botón «Tallas» o menú Escalado). Por defecto 36–44 con base 40.
- **Regla de escalado por punto**: selecciona un punto y escribe ΔX y ΔY para cada salto de talla, en su tarjeta. Botón «Igual en todos» para repetir el primer salto.
- **Ver tallas** (T): todas las tallas superpuestas en colores, con leyenda. Las líneas, curvas y piezas (con su margen) siguen a sus puntos en cada talla.
- **Copiar escalado** (G) de un punto a otros, con opción de invertir X o Y para piezas simétricas.
- Si cambias el número de tallas, las reglas se ajustan solas.
- Formato de proyecto .gbc versión 4. Los proyectos anteriores se siguen abriendo.

## [0.5.0]

Nuevo diseño, más moderno y fácil, con las mismas funciones.

- Barra lateral de herramientas con iconos, agrupada en Selección, Punto, Línea, Pieza y Medir.
- Atajos de una tecla para cada herramienta (L Línea, C Curva, R Rectángulo, K Pieza…). Lista completa en **Ayuda → Atajos de teclado**.
- Barra de comandos con Nuevo, Abrir, Guardar, Deshacer, Rehacer y Ajustar vista.
- Panel derecho en tarjetas: opciones de la herramienta arriba y datos de la selección debajo.
- Aspecto de Windows 11 (controles redondeados) y colores del logo.
- Lienzo más limpio y mensaje de bienvenida cuando el proyecto está vacío.

## [0.4.0]

Piezas de patrón, en el nuevo menú **Pieza**.

- **Crear pieza**: clic en las líneas del contorno en cualquier orden y Intro. Se crea con margen de 1 cm y línea de hilo.
- **Margen de costura** por tramo o para todo el contorno. La línea de corte se calcula sola, con esquinas en punta.
- **Piquetes** sobre el contorno (con imán a los puntos).
- **Línea de hilo**: dos clics dentro de la pieza.
- Selecciona una pieza haciendo clic dentro: nombre editable, perímetros de costura y de corte, área, márgenes y piquetes. Supr borra la pieza (sus líneas se quedan).
- La pieza sigue a sus líneas: si mueves un punto, la pieza, su margen y sus piquetes se adaptan.
- Formato de proyecto .gbc versión 3. Los proyectos anteriores se siguen abriendo.

## [0.3.0]

Herramientas de construcción, organizadas como en AccuMark en los menús Punto, Línea y Medir.

- **Curva**: clic en varios puntos; Intro, doble clic o clic derecho para terminar. La curva pasa por todos los puntos.
- **Rectángulo**: ancho y alto en cm; esquina con un clic o escribiendo X e Y.
- **Paralela** a una recta o curva, a la distancia que escribas, del lado que elijas con el ratón.
- **Perpendicular** de la longitud que escribas, desde cualquier sitio de una línea.
- **Punto en línea** a una distancia en cm o a un porcentaje, medido a lo largo de la línea desde el extremo más cercano al clic.
- **Intersección** entre dos líneas o curvas.
- **Medir distancia** entre dos puntos (con Δx y Δy).
- Las líneas seleccionadas muestran su tipo, sus puntos y su longitud real (también en curvas).
- Formato de proyecto .gbc versión 2. Los proyectos de versiones anteriores se siguen abriendo.

## [0.2.0]

- Instalador `GebeCAD-Setup-0.2.0.exe`: crea el icono en el escritorio y en el menú Inicio, y se puede desinstalar desde «Aplicaciones instaladas» de Windows. No pide permisos de administrador.
- Logo de GEBECAD en la ventana, la barra de tareas y el escritorio.
- Si escribes una medida absurdamente grande, se rechaza en lugar de crear un punto que luego no se podría guardar.

## [0.1.0]

Primera versión de prueba.

- Dibujar puntos con un clic o escribiendo X e Y en cm.
- Unir dos puntos con una línea y ver su longitud.
- Mover un punto escribiendo el desplazamiento exacto.
- Zoom con la rueda, desplazar con el botón central o espacio + arrastrar, rejilla en cm.
- Deshacer y rehacer.
- Guardar y abrir proyectos .gbc, con copia .bak y protección ante cortes.
- Botón Ayuda → Buscar actualizaciones, con verificación de firma.
